using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Isekai.Core;
using Isekai.Presentation.Town;
using Isekai.Presentation.UI;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Town;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>
/// Visite du hameau (notes de conception §11.1) : le village fait partie du monde. On y entre à
/// pied, sans chargement ni fenêtre ; dès les premières maisons, la marche devient celle du hameau
/// (<see cref="HamletView"/>), avec ses habitants et ses lieux.
/// </summary>
/// <remarks>
/// <para>
/// Le monde est figé pendant la visite (monstres, aventuriers) ; seuls l'heure et les habitants
/// continuent de vivre.
/// </para>
/// <para>
/// Les fenêtres existantes (guilde, marchand, auberge, habitants, entraînement) restent : on les
/// ouvre depuis un objet ou un personnage du hameau.
/// </para>
/// </remarks>
public partial class WorldController
{
    /// <summary>Distance de caméra dans le hameau (plus près qu'en exploration).</summary>
    private const float HamletZoom = 16f;

    /// <summary>Les habitants s'écartent un peu plus de leur lieu qu'en exploration (échelle du hameau).</summary>
    private const float HamletJitter = 4f;

    /// <summary>Le héros est dans le hameau.</summary>
    private bool InHamlet { get; set; }

    /// <summary>Pose le hameau dans le monde, porche tourné vers le point de départ.</summary>
    private void PlaceHamlet()
    {
        if (_here is not { } here || Village?.Scene?.Instantiate() is not HamletView hamlet)
        {
            Log.Error(LogCategory, "Scène du hameau manquante.");
            return;
        }

        hamlet.Name = here.Index == 0 ? "Hamlet" : $"Hamlet{here.Index + 1}";
        hamlet.Plan = VillagePlan.Of(Village.Layout);
        System.Numerics.Vector2 center = Grid.Layout.HexToWorld(VillageCell);
        hamlet.Position = new Vector3(center.X, 0f, center.Y);
        hamlet.Rotation = new Vector3(0f, YawOf(here), 0f);
        Grid.AddChild(hamlet);
        here.Hamlet = hamlet;
        if (hamlet.GetNodeOrNull<Node3D>("Buildings/Gate") is { } gate)
        {
            PaintName(gate, Village.Name, new Vector3(0f, 0.81f, 0.06f), 0.013f, 0.52f, 0.0021f);
        }

        hamlet.Walker.Habits = _habits;
        hamlet.Walker.IsPaused = () => MenuOpen || _changingRoom;
        hamlet.Walker.People = () => PeopleIn(null);
        hamlet.Walker.PersonModel = VillagerModel;
        hamlet.Walker.Interacted += OnHamletInteraction;
    }

    /// <summary>Le chemin du départ arrive droit sur le porche.</summary>
    private float YawOf(Settlement settlement)
    {
        HexCoord from = RoadOrigin(settlement);
        System.Numerics.Vector2 away = Grid.Layout.HexToWorld(from) - Grid.Layout.HexToWorld(settlement.Cell);
        return Mathf.Atan2(away.X, away.Y);
    }

    /// <summary>D'où vient le chemin : vers la capitale, du dernier village ; vers un village mort, de celui que disent ses données.</summary>
    private HexCoord RoadOrigin(Settlement settlement)
        => settlement.Data.IsFallen ? _settlements.FirstOrDefault(s => s.Data.Id == settlement.Data.RoadFrom)?.Cell ?? HexCoord.Zero
            : settlement.Data.IsRemote && settlement.Index > 0 ? _settlements[settlement.Index - 1].Cell : HexCoord.Zero;

    /// <summary>Terrain aplani sous le hameau, et usure de ses sentes, pour le relief du monde.</summary>
    private Clearing[] VillageGrounds()
    {
        return _settlements.Select(settlement =>
        {
            System.Numerics.Vector2 center = Grid.Layout.HexToWorld(settlement.Cell);
            var toLocal = System.Numerics.Matrix3x2.CreateTranslation(-center) * System.Numerics.Matrix3x2.CreateRotation(YawOf(settlement));
            VillagePlan plan = VillagePlan.Of(settlement.Data.Layout);
            return new Clearing(center, plan.Radius, at => plan.Worn(System.Numerics.Vector2.Transform(at, toLocal)), at => plan.Holds(System.Numerics.Vector2.Transform(at, toLocal)));
        }).ToArray();
    }

    /// <summary>Le héros passe la limite du hameau, dans un sens ou dans l'autre.</summary>
    private void WatchHamletBorder()
    {
        // Dans une salle, le héros est loin sous le hameau : la limite ne le concerne pas.
        if (Hamlet is null || _combat is not null || Indoors || InCart)
        {
            return;
        }

        if (!InHamlet && Hamlet.Holds(_heroView.GlobalPosition, margin: 1f))
        {
            EnterHamlet();
        }
        else if (InHamlet && !Hamlet.Holds(_heroView.GlobalPosition))
        {
            LeaveHamlet();
        }
    }

    private void EnterHamlet()
    {
        if (Hamlet is null)
        {
            return;
        }

        StopWalking();
        HideGroundMark();
        InHamlet = true;
        LeaveHorse();
        Hamlet.Walker.Enter(_heroView, CameraRig, Camera);
        if (_enteringVillage)
        {
            _enteringVillage = false;
            Hamlet.WalkIn();
        }

        _keyBadge.Visible = false;
        CameraRig.FollowTarget = _heroView;
        CameraRig.ZoomTo(HamletZoom);
        RefreshVillagersVisibility();
        Hud.ShowHamlet();
        if (_here is { Welcomed: false } here)
        {
            here.Welcomed = true;
            if (!here.Visited)
            {
                here.Visited = true;
                Discover(here);
                RefreshFog(force: true);
                RememberDeed(DeedKind.FirstVisit, here.Data.Name);
            }

            Hud.Flash(Village!.Name.ToUpperInvariant(), $"Approche-toi des gens et des lieux, puis {InputActions.KeyOf(InputActions.Interact)}.", 2.2);
        }

        Log.Info(LogCategory, $"Entrée dans le hameau : {Village!.Name}.");
    }

    private void LeaveHamlet()
    {
        InHamlet = false;
        Hamlet?.Walker.Leave();
        CameraRig.ZoomTo(ExplorationZoom);
        Hud.ShowExploration();
        EnterCell(Grid.WorldToCell(_heroView.GlobalPosition));
        RefreshExplorationHud();
        SaveNow();
        Log.Info(LogCategory, "Sortie du hameau.");
    }

    private Node3D? VillagerModel(string id) => Villagers.FirstOrDefault(v => v.Data.Id == id)?.View ?? TavernModel(id);

    /// <summary>Les habitants présents (dans cette salle, ou dehors), comme interactions « parler à … ».</summary>
    private IEnumerable<TownInteraction> PeopleIn(RoomView? room)
        => Hamlet is null
            ? Enumerable.Empty<TownInteraction>()
            : Villagers
                .Where(v => v.View.Visible && (room is not null ? !v.View.IsLying && room.InRoom(v.View.GlobalPosition) : !Routine.IsHome(v.Current?.Place) && !RoomView.Holds(v.View.GlobalPosition)))
                .Select(v => new TownInteraction(v.Data.Id, TownInteractionKind.Talk, $"parler à {v.Data.Name}", room?.Flat(v.View.GlobalPosition) ?? Hamlet.GroundOf(v.View), 2.6f))
                .Concat(room is TavernView tavern ? TavernLife(tavern) : Enumerable.Empty<TownInteraction>());

    private void OnHamletInteraction(TownInteraction interaction)
    {
        switch (interaction.Kind)
        {
            case TownInteractionKind.Talk:
                if (Villagers.FirstOrDefault(v => v.Data.Id == interaction.Id) is { } villager)
                {
                    TalkTo(villager);
                }

                break;
            case TownInteractionKind.Enter when BackRooms.FirstOrDefault(r => r.Name == interaction.Id) is { } back:
                _ = ThroughTheDoor(() => EnterBackRoom(back.Place));
                break;
            case TownInteractionKind.Enter:
                if (Houses.FirstOrDefault(h => h.Place == interaction.Id) is { } house)
                {
                    KnockAt(house);
                    break;
                }

                _ = ThroughTheDoor(() => EnterRoom(interaction.Id == "TavernDoor" ? Tavern : Hall));
                break;
            case TownInteractionKind.Leave:
                _ = ThroughTheDoor(ParentOf(_room) is not null ? LeaveBackRoom : LeaveRoom);
                break;
            case TownInteractionKind.Look when _room is HouseView visited:
                LookAt(visited, interaction);
                break;
            case TownInteractionKind.Bed:
                OpenBed();
                break;
            case TownInteractionKind.Supper:
                _heroView.PlayIdle();
                _choiceMenu.Open("LA MARMITE", "Toujours tiède. Personne ne t'a jamais vu te servir, et personne n'y croit.", () => new[] { SoupChoice() }, "banner_village");
                break;
            case TownInteractionKind.Chest:
                OpenChest();
                break;
            case TownInteractionKind.Work:
                VisitWork(interaction.Id);
                break;
            case TownInteractionKind.Fair:
                OpenFair();
                break;
            case TownInteractionKind.Banquet:
                OpenBanquet();
                break;
            case TownInteractionKind.Coach:
                OpenCoach();
                break;
            case TownInteractionKind.Shrine:
                OpenSanctuary();
                break;
            case TownInteractionKind.Stable:
                OpenStable();
                break;
            case TownInteractionKind.ReadBoard:
                OpenBoard();
                break;
            case TownInteractionKind.Table:
                OpenTable(interaction.Id);
                break;
            case TownInteractionKind.Brawl:
                OpenBrawl();
                break;
            case TownInteractionKind.ReadGroups:
                OpenRequests();
                break;
            default:
                _heroView.PlayIdle();
                int tab = int.TryParse(interaction.Id, out int asked) ? asked : 0;
                if (tab == MerchantTab)
                {
                    VisitStall(interaction);
                    break;
                }

                // L'atelier et le mannequin restent à disposition : le maître, lui, se rencontre.
                _villageMenu.Open(this, tab);
                break;
        }
    }

    /// <summary>Le héros s'adresse à quelqu'un : ce qu'il dit, puis ce qu'il peut faire pour lui.</summary>
    private void TalkTo(Villager villager)
    {
        villager.View.Frozen = Indoors;
        villager.View.FaceTowards(_heroView.GlobalPosition);
        _heroView.FaceTowards(villager.View.GlobalPosition);
        if (villager.Data.Post == "desk")
        {
            OpenCounter(villager);
            return;
        }

        string Line() => Talk(villager.Data.Id).Replace($"{villager.Data.Name} : ", string.Empty);
        // D'abord ce qu'il a entendu dire du héros ; ensuite, la conversation ordinaire.
        string hello = WatchTalk(villager.Data.Id) ?? FirstDayTalk(villager.Data.Id) ?? OtherTalk(villager) ?? FeastTalk(villager) ?? (Remark(villager) is { } remark ? $"« {remark} »" : StoryTalk(villager) ?? FavourTalk(villager) ?? MemoryTalk(villager) ?? WeatherTalk(villager) ?? Line());
        _choiceMenu.Open($"{villager.Data.Name} · {villager.Data.Role}", hello, () =>
        {
            var choices = new List<MenuChoice> { new("DISCUTER", Line) };
            choices.InsertRange(0, StoryChoices(villager.Data.Id, villager.Data.Name).Concat(FavourChoices(villager)).Concat(PageChoices(villager)));
            choices.InsertRange(0, KnackerChoices(villager));
            choices.AddRange(WorksChoices(villager));
            choices.AddRange(FeastChoices(villager));
            choices.AddRange(TradeChoices(villager));
            choices.AddRange(TavernChoices(villager));
            choices.AddRange(FamilyChoices(villager));
            return choices;
        }, "banner_village");
    }

    /// <summary>Où se tient un habitant pour telle activité : à la taverne, à la guilde ou chez lui, il est à l'intérieur.</summary>
    private Vector3 HamletSpot(Villager villager, string place)
        => RoomOf(place)?.PostOf(villager.Data.Post, villager.Index)
            ?? BackRoom(place)?.SpotOf(false, 0)
            ?? (Routine.IsHome(place) ? HouseOf(villager)?.SpotOf(place == Routine.Bed, RankAtHome(villager)) : null)
            ?? Hamlet!.PlacePosition(Routine.IsHome(place) ? villager.Data.Home.Length > 0 ? villager.Data.Home : Routine.Home : place, villager.Index)
                + (Routine.IsHome(place) || Hamlet.FacingAt(place, villager.Index) is not null ? Vector3.Zero : villager.Jitter * HamletJitter);

    /// <summary>
    /// Un habitant change d'activité : il marche jusqu'au lieu (en contournant
    /// les bâtiments) ; s'il rentre chez lui, il reste visible jusqu'à sa porte.
    /// </summary>
    private async Task WalkInHamlet(Villager villager, string place)
    {
        if (Hamlet is null)
        {
            return;
        }

        RoomView? room = InsideFor(villager, place);
        villager.HomeBound = Routine.IsHome(place) && room is null;
        villager.View.LieDown(null);
        RefreshVillagersVisibility();
        const float speed = VillagerWalkSpeed * 1.25f;
        Vector3 goal = HamletSpot(villager, place);
        RoomView? from = Rooms.FirstOrDefault(r => r.Near(villager.View.GlobalPosition));
        if (from is not null && from == room)
        {
            // Il ne sort pas : il traverse la pièce.
            await villager.View.MoveAlong(room.PathAroundBar(villager.View.GlobalPosition, goal), speed);
            Settle(villager, place);
            return;
        }

        if (from is not null)
        {
            // Il quitte son comptoir et passe la porte (dehors, on le voit sortir).
            await villager.View.MoveAlong(from.PathAroundBar(villager.View.GlobalPosition, from.PlacePosition("door")), speed);
            villager.View.SnapTo(DoorOf(from));
        }

        if (room is not null)
        {
            await villager.View.MoveAlong(Hamlet.PathBetween(villager.View.GlobalPosition, DoorOf(room)), speed);
            villager.View.SnapTo(room.PlacePosition("door"));
            await villager.View.MoveAlong(room.PathAroundBar(villager.View.GlobalPosition, goal), speed);
            Settle(villager, place);
        }
        else
        {
            await villager.View.MoveAlong(Hamlet.PathBetween(villager.View.GlobalPosition, goal), speed);
            if (Hamlet?.FacingAt(place, villager.Index) is { } facing && villager.Current?.Place == place)
            {
                villager.View.FaceTowards(villager.View.GlobalPosition + facing);
            }
        }

        villager.HomeBound = false;
        if (Hamlet is not null)
        {
            RefreshVillagersVisibility();
        }
    }

    /// <summary>Arrivé dans une pièce : tourné vers la salle, vers son ouvrage, ou couché.</summary>
    private void Settle(Villager villager, string place)
    {
        if (villager.Current?.Place != place || InsideFor(villager, place) is not { } room)
        {
            // Entre-temps, l'heure l'a appelé ailleurs.
            return;
        }

        Vector3 at = villager.View.GlobalPosition;
        if (room is not HouseView house)
        {
            villager.View.FaceTowards(at + (at.X < room.GlobalPosition.X ? Vector3.Right : Vector3.Back));
            return;
        }

        bool asleep = place == Routine.Bed;
        Vector3 facing = house.FacingOf(asleep, RankAtHome(villager));
        if (asleep)
        {
            villager.View.FaceNow(at + facing);
            villager.View.LieDown(BedHeight);
        }
        else
        {
            villager.View.FaceTowards(at + facing);
        }
    }
}
