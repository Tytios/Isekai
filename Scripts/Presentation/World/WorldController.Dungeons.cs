using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.UI;
using Isekai.Simulation.Journal;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Living;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Town;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>
/// Les donjons (demande de l'auteur du 25/12/2026) : des lieux fixes, avec leur histoire et leurs occupants. On y marche,
/// on s'y cache et on s'y bat comme dans un repaire (<c>WorldController.Den.cs</c>) ; ici, seulement ce qui leur est
/// propre : où ils s'ouvrent, qui les occupe, ce qui reste vidé. Les règles sont dans <see cref="Dungeons"/>.
/// </summary>
public partial class WorldController
{
    private const float GateReach = 5.5f;

    /// <summary>Rayon du porche et de ses rochers.</summary>
    private const float GateFootprint = 4.4f;

    /// <summary>Décalage permis dans sa dalle.</summary>
    private const float GateShift = 3.5f;

    /// <summary>Un donjon posé dans le monde.</summary>
    /// <param name="Data">Lequel.</param>
    /// <param name="Cell">Sa dalle.</param>
    /// <param name="At">Le coin plat de la dalle où se dresse le porche.</param>
    private sealed record DungeonSite(DungeonResource Data, HexCoord Cell, Vector3 At)
    {
        public Node3D? View { get; set; }
    }

    private readonly List<DungeonSite> _dungeonSites = new();
    private readonly Dictionary<string, DungeonState> _dungeonStates = new();

    /// <summary>Le donjon où se trouve le héros.</summary>
    private DungeonSite? _dungeon;

    /// <summary>Le monde vivant tient les comptes ; avant son réveil, il n'y a que la sauvegarde.</summary>
    private DungeonState StateOf(DungeonSite site) => _living?.Depths.StateOf(site.Data.Id) ?? _dungeonStates.GetValueOrDefault(site.Data.Id) ?? new DungeonState(site.Data.Id);

    private static Delve LandOf(DungeonSite site)
    {
        MonsterResource kin = site.Data.Dwellers[0];
        return new Delve(site.Data.Id, site.Data.Name, kin.Id, kin.Name, kin.Plural, site.Cell, site.Data.Level, site.Data.Rooms, site.Data.Crowd);
    }

    /// <summary>Les donjons entrent dans le monde vivant : ils s'y remplissent, et ceux qui en sortent rôdent autour du porche.</summary>
    private void OpenDepths(LivingWorld living)
    {
        foreach (DungeonSite site in _dungeonSites.Where(s => s.Data.Dwellers.Count > 0))
        {
            Delve land = LandOf(site);
            List<HexCoord> around = site.Cell.Neighbors().Where(c => IsLand(c) && !InVillage(c)).ToList();
            _lairsOf[land.StrayId] = (site.Data.Dwellers[0], around.Count > 0 ? around : new List<HexCoord> { site.Cell });
            living.Depths.Open(land, _dungeonStates.GetValueOrDefault(site.Data.Id));
        }

        living.Depths.IsHeld = id => (_outingHome ?? _dungeon)?.Data.Id == id;
    }

    // ───────────────────────────── Dans le monde ─────────────────────────────

    private void PlaceDungeons(IReadOnlyCollection<HexCoord> avoid)
    {
        // Les derniers venus se placent après les autres : dans une partie commencée, aucun porche ne change de place.
        List<DungeonResource> all = Catalog.Dungeons.OrderBy(d => d.Style >= DenStyle.Cistern).ThenBy(d => d.Distance).ToList();
        IReadOnlyList<HexCoord> cells = Dungeons.Place(_world.CellAt, all.Select(d => d.Distance).ToList(), Seed,
            c => avoid.All(a => a.DistanceTo(c) > 1) && _ruins.All(r => r.DistanceTo(c) > 1) && !InVillage(c) && !OnAnyRoad(c)
                && Grid.FootingAt(Grid.CellToWorld(c), GateFootprint, GateShift).IsSound);
        _dungeonSites.AddRange(all.Zip(cells, (data, cell) => new DungeonSite(data, cell, Grid.SetDown(Grid.CellToWorld(cell), GateFootprint, GateShift))));
        // Aucun arbre contre un porche : les morceaux de monde déjà dessinés le sont à nouveau.
        foreach (HexCoord cell in _dungeonSites.Select(d => d.Cell).Where(_map.Contains).DistinctBy(c => ChunkCoord.Of(c, ChunkSize)))
        {
            RebuildChunkOf(cell);
        }

        Log.Info(LogCategory, $"Donjons : {string.Join(", ", _dungeonSites.Select(d => $"{d.Data.Id} {d.Cell}"))}.");
    }

    /// <summary>Un porche au milieu de la route arrêterait les carrioles.</summary>
    private bool OnAnyRoad(HexCoord cell)
    {
        System.Numerics.Vector2 at = Grid.Layout.HexToWorld(cell);
        return Grid.Terrain is { } ground && cell.Neighbors().Select(n => (Grid.Layout.HexToWorld(n) + at) / 2).Append(at).Any(ground.Relief.IsOnRoad);
    }

    /// <summary>Les porches des environs : ils n'existent que là où le monde est chargé.</summary>
    private void RefreshGates()
    {
        foreach (DungeonSite site in _dungeonSites)
        {
            if (site.View is { } gone && !_map.Contains(site.Cell))
            {
                _obstacles.Remove(GateObstacle(site));
                gone.QueueFree();
                site.View = null;
            }

            if (site.View is null && _map.Contains(site.Cell))
            {
                Node3D gate = (_gateModel ??= GD.Load<PackedScene>("res://Assets/Models/Generated/village/dungeon_gate.glb")).Instantiate<Node3D>();
                gate.Name = "Dungeon_" + site.Data.Id;
                Grid.AddChild(gate);
                gate.GlobalPosition = site.At;
                gate.Rotation = new Vector3(0f, GateYaw(site), 0f);
                site.View = gate;
                if (site.Data.Style is DenStyle.Cistern or DenStyle.Quarry)
                {
                    HangLantern(gate);
                }

                _obstacles.Add(GateObstacle(site));
            }

            if (site.View is { } view)
            {
                view.Visible = _fog.IsVisible(site.Cell) || _fog.Explored.Contains(site.Cell);
            }
        }
    }

    // Gardés d'un porche à l'autre : rechargés à chaque fois, ils tombaient parfois pendant que le moteur les libérait (erreur rare).
    private PackedScene? _gateModel;
    private PackedScene? _lanternModel;

    /// <summary>La lanterne qu'on prend en descendant là où l'on n'y voit rien : elle se voit du dehors.</summary>
    private void HangLantern(Node3D gate)
    {
        var hook = new Node3D { Name = "Lantern", Position = new Vector3(0.62f, 2.1f, 0.12f) };
        var iron = new StandardMaterial3D { AlbedoColor = new Color(0.13f, 0.12f, 0.12f), Roughness = 0.8f };
        hook.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.014f, BottomRadius = 0.014f, Height = 1.45f, RadialSegments = 5, Rings = 1, Material = iron }, Position = Vector3.Up * 1.05f });
        var lamp = (_lanternModel ??= GD.Load<PackedScene>("res://Assets/Models/Generated/den/den_lantern.glb")).Instantiate<Node3D>();
        lamp.Scale = Vector3.One * 1.6f;
        hook.AddChild(lamp);
        hook.AddChild(new OmniLight3D { LightColor = new Color(1f, 0.74f, 0.44f), LightEnergy = 1.6f, OmniRange = 5f, OmniAttenuation = 1.2f, Position = new Vector3(0f, 0.1f, 0.6f) });
        gate.AddChild(hook);
    }

    /// <summary>Le porche regarde vers le départ : c'est de là qu'on arrive.</summary>
    private float GateYaw(DungeonSite site)
    {
        Vector3 way = Grid.CellToWorld(HexCoord.Zero) - site.At;
        return Mathf.Atan2(way.X, way.Z);
    }

    private (Vector2 Center, float Radius) GateObstacle(DungeonSite site)
    {
        float yaw = GateYaw(site);
        Vector3 at = site.At - (new Vector3(Mathf.Sin(yaw), 0f, Mathf.Cos(yaw)) * 1.9f);
        return (new Vector2(at.X, at.Z), 2.9f);
    }

    private Offer? GateOffer(Vector3 hero)
        => !IsGuest && _dungeonSites.FirstOrDefault(d => d.View is { Visible: true } gate && Flat2(gate.GlobalPosition - hero).Length() <= GateReach) is { } site
            ? new Offer($"descendre : {site.Data.Name}", () => OpenGate(site), ContourKind.Attack, site.View!) { Detail = site.Data.Name }
            : null;

    private void OpenGate(DungeonSite site)
    {
        StopWalking();
        if (_living is not { } living)
        {
            return;
        }

        DungeonState state = StateOf(site);
        Delve land = LandOf(site);
        int cleared = Enumerable.Range(0, site.Data.Rooms).Count(state.IsCleared);
        int level = site.Data.Level + Dungeons.Hardening(state.Times);
        string where = state.EmptyAt is not null ? "Plus un bruit. Tu connais chaque marche, maintenant."
            : cleared > 0 ? "Tu reconnais l'odeur. Les salles vidées le sont encore. Pas pour longtemps."
            : living.Depths.Outside(land) > 0 ? "La terre est piétinée devant le porche. Des pas en sortent. Aucun n'y retourne."
            : living.Depths.IsWorrying(land) ? "Ça remue, en bas. Beaucoup. On dirait qu'ils se marchent dessus."
            : state.Times > 0 ? "C'était vide. Ça ne l'est plus : d'autres ont trouvé la porte."
            : site.Data.Threshold;
        string gauge = level - _progress.Level is var gap && gap >= 5 ? "À vue de nez, ce qui vit là te mangerait sans s'asseoir."
            : gap >= 2 ? "C'est plus fort que toi. Pas de beaucoup, mais c'est chez eux."
            : gap >= -2 ? "Tu devrais t'en sortir, si tu ne fais pas le malin."
            : "Rien là-dedans ne devrait te faire peur.";
        _choiceMenu.Open(site.Data.Name, (state.EmptyAt is null ? $"{where}\n{gauge}" : where) + BagText(site), () => new List<MenuChoice>
        {
            new("DESCENDRE", () =>
            {
                _ = ThroughTheDoor(() => EnterDungeon(site));
                return null;
            }, _stamina.CanEngage, state.EmptyAt is null ? "Ressortir avant la fin est permis. Mais derrière toi, ils se réinstallent." : string.Empty),
        }.Concat(ShortcutChoices(site)).ToList(), "banner_choice", needs: () => state.EmptyAt is null || IsDeep(site) ? LootRule() : System.Array.Empty<MenuNeed>());
    }

    /// <summary>
    /// À qui est le butin, en trois images, avant de descendre : la règle se lit à la porte, pas sur l'écran de défaite
    /// (demande de l'auteur, 31/12/2026).
    /// </summary>
    private static IReadOnlyList<MenuNeed> LootRule() => new[]
    {
        new MenuNeed(Glyphs.Get("walk"), "si tu ressors", "TOUT À TOI", true),
        new MenuNeed(Glyphs.Get("fight"), "si tu bats le maître", "TOUT À TOI", true),
        new MenuNeed(Glyphs.Get("trash"), "si tu tombes", "MOITIÉ PERDUE", false),
    };

    // ───────────────────────────── Dedans ─────────────────────────────

    private void EnterDungeon(DungeonSite site)
    {
        if (InDen || IsGuest || site.Data.Dwellers.Count == 0 || (site.Data.Master is null && !OnAFloor) || _living is not { } living)
        {
            return;
        }

        GetReadyToDescend();
        BeginOuting(site);
        _dungeon = site;
        Delve land = LandOf(site);
        int crewRoom = OnAFloor ? NoCrew() : SendCrewAhead(site, land, living.Depths);
        DungeonState state = StateOf(site);
        IReadOnlyList<int> crowds = OnAFloor ? Outings.Crowds(_outing!.Way, site.Data.Crowd) : living.Depths.Crowds(land);
        List<DenSide> sides = OnAFloor ? Outings.Sides(_outing!.Depth) : Dungeons.Sides(Seed, site.Data.Rooms, state, site.Data.Crowd, secret: site.Data.HasHiddenWay);
        _den = DenView.Create(DenPlan.Dungeon(Seed, site.Data.Id, site.Data.Style, crowds, sides), Grid.CellToWorld(site.Cell), site.Data.Style, HasHatch);
        AddChild(_den);
        int level = site.Data.Level + Dungeons.Hardening(state.Times);
        for (int i = 0; i < _den.Plan.Rooms.Count; i++)
        {
            DenRoom room = _den.Plan.Rooms[i];
            for (int k = 0; k < room.Guards.Count; k++)
            {
                bool boss = room.Lair && k == 0 && site.Data.Master is not null;
                // À la même place, le même : seul un nouveau peuplement change les têtes.
                MonsterResource who = boss ? site.Data.Master! : site.Data.Dwellers[Draw.For(Seed, "dweller-" + site.Data.Id, state.Times, i, k).Next(0, site.Data.Dwellers.Count)];
                WorldMonster dweller = Dweller(who, boss ? level + 2 : level + (OnAFloor ? Outings.LevelBonus(_outing!.Way) : 0));
                if (boss)
                {
                    dweller.IsMaster = true;
                    dweller.DisplayName = site.Data.MasterName;
                    dweller.Toughness = site.Data.MasterToughness;
                    dweller.Hp = dweller.MaxHp;
                }

                else
                {
                    dweller.Toughness = DwellerToughness(site.Data, k) * (OnAFloor ? Outings.Toughness(_outing!.Way) : 1f);
                    dweller.Hp = dweller.MaxHp;
                }

                _guards.Add((dweller, room, room.Guards[k]));
                TakePost(dweller, room.Guards[k]);
            }
        }

        FillNooks(site, _den, level);
        // Le coffre est à qui a eu le maître des lieux, même s'il a contourné du monde pour l'atteindre.
        _denCleared = state.IsCleared(site.Data.Rooms - 1);
        _hoard = _denCleared && !state.Looted ? Dungeons.Hoard(level, state.Times) : 0;
        SettleBelow(_den);
        LayLostBag(_den);
        RestCrew(_den, crewRoom);
        AnnounceDescent(new DenAddress(site.Data.Id, site.Data.Style, Crowds: crowds.ToList(), Sides: sides, Hatch: HasHatch), site.Data.Name, site.Cell);
        Note(NoteKind.Dungeon, $"Descente : {site.Data.Name}, niv. {level}, {_guards.Count} occupants, détours : {string.Join(", ", sides.Select(s => InFrench(s.Kind)))}");
        Log.Info(LogCategory, $"Descente dans {site.Data.Id} : {_guards.Count} occupants, niveau {level}, passage {state.Times + 1}.");
    }

    /// <summary>
    /// Quand la place manque, le manger aussi : les derniers venus sont les plus maigres. Une salle bondée est plus dangereuse,
    /// pas imbattable (mesuré par « --balance=dungeon »).
    /// </summary>
    private static float DwellerToughness(DungeonResource data, int rank) => data.DwellerToughness * (rank < data.Crowd ? 1f : 0.55f);

    /// <summary>Une créature qui n'existe que dans ce donjon. Née plus forte que lui, elle garde son niveau.</summary>
    private WorldMonster Dweller(MonsterResource data, int level)
    {
        SpawnMonster(data, _heroCell);
        WorldMonster monster = _monsters[^1];
        _monsters.Remove(monster);
        monster.LevelBonus = System.Math.Max(0, level - data.Level);
        monster.Hp = monster.MaxHp;
        monster.View.Visible = true;
        return monster;
    }

    /// <summary>Un combat du donjon est fini. Une salle vidée est acquise ; une salle entamée se regroupe si l'on remonte.</summary>
    private void SettleDungeon(CombatSession session, IReadOnlyDictionary<Combatant, WorldMonster> foes)
    {
        if (_dungeon is not { } site || _den is not { } den)
        {
            return;
        }

        foreach ((Combatant combatant, WorldMonster monster) in foes)
        {
            int at = _guards.FindIndex(g => g.Man == monster);
            if (at < 0)
            {
                continue;
            }

            if (combatant.IsAlive && !combatant.HasFled)
            {
                TakePost(monster, _guards[at].Post);
                monster.View.Visible = true;
                continue;
            }

            DenRoom room = _guards[at].Room;
            _guards.RemoveAt(at);
            bool last = _guards.All(g => g.Room != room);
            if (IsNook(den, room))
            {
                if (last)
                {
                    NookEmptied(site, den, room);
                }

                continue;
            }

            _living?.Depths.Fell(LandOf(site), 1);
            if (last)
            {
                RoomEmptied(site, den.Plan.Rooms.ToList().IndexOf(room));
            }
        }

        if (session.Outcome == CombatOutcome.Fled)
        {
            _heroView.SnapTo(den.At(den.Plan.Entrance));
            CameraRig.SnapTo(_heroView.GlobalPosition);
        }

        SaveNow();
    }

    private void RoomEmptied(DungeonSite site, int room)
    {
        if (_living is not { } living)
        {
            return;
        }

        DungeonState state = living.Depths.Clear(LandOf(site), room, PlaySeconds);
        // Le fond vidé, il ne reste rien à demander : la guilde est satisfaite, même s'il restait moins de salles que prévu.
        // On peut l'atteindre par la seconde route.
        bool last = room == site.Data.Rooms - 1;
        Credit(QuestKind.Delve, site.Data.Id, last ? site.Data.Rooms : 1, withFriend: _delver is not null);

        Note(NoteKind.Dungeon, $"Salle {room + 1}/{site.Data.Rooms} vidée");
        Log.Info(LogCategory, $"{site.Data.Id} : salle {room + 1}/{site.Data.Rooms} vidée.");
        if (last)
        {
            _denCleared = true;
            _hoard = OnAFloor ? Outings.Hoard(site.Data.Level, _outing!.Way) : state.Looted ? 0 : Dungeons.Hoard(site.Data.Level + Dungeons.Hardening(state.Times), state.Times);
        }

        if (!last || OnAFloor)
        {
            return;
        }

        RememberDeed(DeedKind.ClearedLair, site.Data.Name);
    }

    /// <summary>Le coffre du fond, et ce que le lieu raconte à qui est allé jusque-là.</summary>
    private void OpenDungeonChest(DungeonSite site)
    {
        if (OnAFloor)
        {
            OpenFloorChest(site, _outing!);
            return;
        }

        DungeonState state = StateOf(site);
        int copper = _hoard;
        _hoard = 0;
        _living?.Depths.Loot(LandOf(site));
        SeededRandom random = Draw.For(Seed, "chest-" + site.Data.Id, state.Times);
        var found = new SortedDictionary<string, int>(System.StringComparer.Ordinal);
        // La première fois, le coffre n'a jamais été ouvert : il est deux fois mieux garni.
        for (int i = state.Times == 0 ? 2 : 1; i > 0; i--)
        {
            foreach ((string id, int count) in Loot.RollTable(_ruinDrops, new Inventory(), random))
            {
                found[id] = found.GetValueOrDefault(id) + count;
            }
        }

        if (state.Times == 0 && site.Data.RarePiece is { } rare && !OwnsItem(rare.Id))
        {
            found[rare.Id] = 1;
        }

        KeepMemento(site);
        bool shared = _delver is not null;
        (copper, found) = ShareChest(site.Data.Name.ToUpperInvariant(), copper, found, random, site.Data.Id);
        // L'objet de l'histoire attend là tant que personne ne l'a rapporté à qui le cherche.
        if (TakeKeepsake(site))
        {
            found[site.Data.Keepsake!.Id] = 1;
        }

        string lesson = LearnFromMaster(site);
        Game.Instance.Audio.Play(Sfx.Coins);
        string loot = string.Join(", ", found.Select(f => $"{ItemName(f.Key)} ×{f.Value}").Append(Coins.Text(copper)));
        Log.Info(LogCategory, $"Coffre de {site.Data.Id} : {loot}.");
        NoteRares(found.Keys);
        _choiceMenu.Open(site.Data.Name, $"{(state.Times == 0 ? site.Data.Story + "\n" : string.Empty)}{(shared ? "Ta part du coffre" : "Dans le coffre")} : {loot}.{RareText(found.Keys)}{lesson}\nLe maître est tombé : tout ton butin est acquis.", () => System.Array.Empty<MenuChoice>(), "banner_choice");
        RefreshExplorationHud();
        SaveNow();
    }
}
