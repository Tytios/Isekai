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

    /// <summary>Le hameau, posé dans le monde pour toute la partie (aucun s'il n'y a pas de village).</summary>
    private HamletView? _hamlet;
    private bool _welcomed;

    /// <summary>Scène du hameau.</summary>
    [ExportGroup("Village")]
    [Export]
    public PackedScene? HamletScene { get; set; }

    /// <summary>Le héros est dans le hameau.</summary>
    private bool InHamlet { get; set; }

    /// <summary>Pose le hameau dans le monde, porche tourné vers le point de départ.</summary>
    private void PlaceHamlet()
    {
        if (HamletScene?.Instantiate() is not HamletView hamlet)
        {
            Log.Error(LogCategory, "Scène du hameau manquante.");
            return;
        }

        hamlet.Name = "Hamlet";
        System.Numerics.Vector2 center = Grid.Layout.HexToWorld(_village);
        hamlet.Position = new Vector3(center.X, 0f, center.Y);
        hamlet.Rotation = new Vector3(0f, VillageYaw, 0f);
        Grid.AddChild(hamlet);
        _hamlet = hamlet;
        hamlet.Walker.IsPaused = () => MenuOpen || _changingRoom;
        hamlet.Walker.People = () => PeopleIn(hall: false);
        hamlet.Walker.PersonModel = VillagerModel;
        hamlet.Walker.Interacted += OnHamletInteraction;
    }

    /// <summary>Le chemin du départ arrive droit sur le porche.</summary>
    private float VillageYaw
    {
        get
        {
            System.Numerics.Vector2 away = Grid.Layout.HexToWorld(HexCoord.Zero) - Grid.Layout.HexToWorld(_village);
            return Mathf.Atan2(away.X, away.Y);
        }
    }

    /// <summary>Terrain aplani sous le hameau, et usure de ses sentes, pour le relief du monde.</summary>
    private Clearing[] VillageGrounds()
    {
        if (Village is null)
        {
            return System.Array.Empty<Clearing>();
        }

        var center = Grid.Layout.HexToWorld(new HexCoord(Village.Cell.X, Village.Cell.Y));
        _village = new HexCoord(Village.Cell.X, Village.Cell.Y);
        var toLocal = System.Numerics.Matrix3x2.CreateTranslation(-center) * System.Numerics.Matrix3x2.CreateRotation(VillageYaw);
        return new[] { new Clearing(center, VillagePlan.Radius, at => VillagePlan.Worn(System.Numerics.Vector2.Transform(at, toLocal))) };
    }

    /// <summary>Le héros passe la limite du hameau, dans un sens ou dans l'autre.</summary>
    private void WatchHamletBorder()
    {
        // Dans le hall, le héros est loin sous le hameau : la limite ne le concerne pas.
        if (_hamlet is null || _combat is not null || InHall)
        {
            return;
        }

        if (!InHamlet && _hamlet.Holds(_heroView.GlobalPosition, margin: 1f))
        {
            EnterHamlet();
        }
        else if (InHamlet && !_hamlet.Holds(_heroView.GlobalPosition))
        {
            LeaveHamlet();
        }
    }

    private void EnterHamlet()
    {
        if (_hamlet is null)
        {
            return;
        }

        StopWalking();
        HideGroundMark();
        InHamlet = true;
        _hamlet.Walker.Enter(_heroView, CameraRig, Camera);
        if (_enteringVillage)
        {
            _enteringVillage = false;
            _hamlet.WalkIn();
        }

        _worldPrompt.Visible = false;
        CameraRig.FollowTarget = _heroView;
        CameraRig.ZoomTo(HamletZoom);
        RefreshVillagersVisibility();
        Hud.ShowHamlet();
        if (!_welcomed)
        {
            _welcomed = true;
            Hud.Flash(Village!.Name.ToUpperInvariant(), $"Approche-toi des gens et des lieux, puis {InputActions.KeyOf(InputActions.Interact)}.", 2.2);
        }

        Log.Info(LogCategory, $"Entrée dans le hameau : {Village!.Name}.");
    }

    private void LeaveHamlet()
    {
        InHamlet = false;
        _hamlet?.Walker.Leave();
        CameraRig.ZoomTo(ExplorationZoom);
        Hud.ShowExploration();
        EnterCell(Grid.WorldToCell(_heroView.GlobalPosition));
        RefreshExplorationHud();
        SaveNow();
        Log.Info(LogCategory, "Sortie du hameau.");
    }

    private Node3D? VillagerModel(string id) => _villagers.FirstOrDefault(v => v.Data.Id == id)?.View;

    /// <summary>Les habitants présents (dehors ou dans le hall), comme interactions « parler à … ».</summary>
    private IEnumerable<TownInteraction> PeopleIn(bool hall)
        => _hamlet is null || _hall is null
            ? Enumerable.Empty<TownInteraction>()
            : _villagers
                .Where(v => v.View.Visible && v.Current?.Place != "home" && (hall ? _hall.InRoom(v.View.GlobalPosition) : !GuildHallView.Holds(v.View.GlobalPosition)))
                .Select(v => new TownInteraction(v.Data.Id, TownInteractionKind.Talk, $"parler à {v.Data.Name}", hall ? _hall.Flat(v.View.GlobalPosition) : _hamlet.GroundOf(v.View), 2.6f));

    private void OnHamletInteraction(TownInteraction interaction)
    {
        switch (interaction.Kind)
        {
            case TownInteractionKind.Talk:
                if (_villagers.FirstOrDefault(v => v.Data.Id == interaction.Id) is { } villager)
                {
                    villager.View.Frozen = InHall;
                    villager.View.FaceTowards(_heroView.GlobalPosition);
                    _heroView.FaceTowards(villager.View.GlobalPosition);
                    if (villager.Data.Post == "desk")
                    {
                        OpenCounter(villager);
                        break;
                    }

                    string Line() => Talk(villager.Data.Id).Replace($"{villager.Data.Name} : ", string.Empty);
                    _choiceMenu.Open($"{villager.Data.Name} · {villager.Data.Role}", Line(), () =>
                    {
                        var choices = new List<MenuChoice> { new("DISCUTER", Line) };
                        if (villager.Data.ServiceLabel.Length > 0)
                        {
                            choices.Add(new MenuChoice(villager.Data.ServiceLabel, () =>
                            {
                                _villageMenu.Open(this, villager.Data.ServiceTab);
                                return null;
                            }));
                        }

                        return choices;
                    }, "banner_village");
                }

                break;
            case TownInteractionKind.Enter:
                _ = ThroughTheDoor(EnterHall);
                break;
            case TownInteractionKind.Leave:
                _ = ThroughTheDoor(LeaveHall);
                break;
            case TownInteractionKind.ReadBoard:
                OpenBoard();
                break;
            case TownInteractionKind.ReadGroups:
                OpenRequests();
                break;
            default:
                _heroView.PlayIdle();
                _villageMenu.Open(this, int.TryParse(interaction.Id, out int tab) ? tab : null);
                break;
        }
    }

    /// <summary>Où se tient un habitant pour telle activité : à l'auberge, il est à l'intérieur, dans le hall.</summary>
    private Vector3 HamletSpot(Villager villager, string place)
        => place == "tavern" && _hall is not null ? _hall.PostOf(villager.Data.Post, villager.Index)
            : _hamlet!.PlacePosition(place, villager.Index) + (place == "home" ? Vector3.Zero : villager.Jitter * HamletJitter);

    /// <summary>
    /// Un habitant change d'activité : il marche jusqu'au lieu (en contournant
    /// les bâtiments) ; s'il rentre chez lui, il reste visible jusqu'à sa porte.
    /// </summary>
    private async Task WalkInHamlet(Villager villager, string place)
    {
        if (_hamlet is null)
        {
            return;
        }

        villager.HomeBound = place == "home";
        RefreshVillagersVisibility();
        const float speed = VillagerWalkSpeed * 1.25f;
        Vector3 goal = HamletSpot(villager, place);
        bool inside = GuildHallView.Holds(villager.View.GlobalPosition);
        if (_hall is not null && inside)
        {
            // Il quitte son comptoir et passe la porte (dehors, on le voit sortir).
            await villager.View.MoveAlong(_hall.PathBetween(villager.View.GlobalPosition, _hall.PlacePosition("door")), speed);
            villager.View.SnapTo(_hamlet.PlacePosition("hall_door", 0));
        }

        if (_hall is not null && GuildHallView.Holds(goal))
        {
            await villager.View.MoveAlong(_hamlet.PathBetween(villager.View.GlobalPosition, _hamlet.PlacePosition("hall_door", 0)), speed);
            villager.View.SnapTo(_hall.PlacePosition("door"));
            await villager.View.MoveAlong(_hall.PathBetween(villager.View.GlobalPosition, goal), speed);
            // Il se tourne vers la salle.
            villager.View.FaceTowards(villager.View.GlobalPosition + (goal.X < _hall.GlobalPosition.X ? Vector3.Right : Vector3.Back));
        }
        else
        {
            await villager.View.MoveAlong(_hamlet.PathBetween(villager.View.GlobalPosition, goal), speed);
        }

        villager.HomeBound = false;
        if (_hamlet is not null)
        {
            RefreshVillagersVisibility();
        }
    }
}
