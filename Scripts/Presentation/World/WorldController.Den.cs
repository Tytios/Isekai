using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.Town;
using Isekai.Presentation.UI;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Living;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Town;
using Vec2 = System.Numerics.Vector2;

namespace Isekai.Presentation.World;

/// <summary>
/// Le repaire des bandits, un donjon à part (demande de l'auteur du 24/12/2026) : on y descend, on y marche de
/// salle en salle, chacune est un combat, et le chef garde le coffre. Le plan vient de <see cref="DenPlan"/>.
/// </summary>
public partial class WorldController
{
    private const float LairScale = 3f;
    private const float LairReach = 6f;

    /// <summary>D'aussi près, un bandit repère celui qui entre.</summary>
    private const float GuardSight = 5.6f;

    /// <summary>D'aussi loin, on peut encore frapper le premier.</summary>
    private const float SurpriseReach = 9.5f;

    private readonly List<(WorldMonster Man, DenRoom Room, Vec2 Post)> _guards = new();
    private DenView? _den;
    private Vector3 _denBack;
    private int _hoard;
    private bool _denCleared;

    private Node3D? _lairView;
    private HexCoord _lairCell;

    private bool InDen => _den is not null;

    // ───────────────────────────── L'entrée, dans le monde ─────────────────────────────

    /// <summary>Le trou au bord de la route : il n'y est que tant que des bandits y vivent.</summary>
    private void RefreshLair()
    {
        if (_lairView is not null && _living?.Camp?.Cell != _lairCell && !_fog.IsVisible(_lairCell))
        {
            _obstacles.Remove(LairObstacle);
            _lairView.QueueFree();
            _lairView = null;
        }

        if (_lairView is null && _living?.Camp is { } camp && _map.Contains(camp.Cell))
        {
            _lairCell = camp.Cell;
            _lairView = GD.Load<PackedScene>("res://Assets/Models/Generated/village/lair_entrance.glb").Instantiate<Node3D>();
            _lairView.Name = "LairEntrance";
            Grid.AddChild(_lairView);
            _lairView.GlobalPosition = Grid.CellToWorld(_lairCell);
            _lairView.Scale = Vector3.One * LairScale;
            // La bouche regarde le premier village : c'est de là que viennent les carrioles.
            Vector3 way = Grid.CellToWorld(_settlements[0].Cell) - _lairView.GlobalPosition;
            _lairView.Rotation = new Vector3(0f, Mathf.Atan2(-way.X, -way.Z), 0f);
            _obstacles.Add(LairObstacle);
        }

        if (_lairView is not null)
        {
            _lairView.Visible = _fog.IsVisible(_lairCell) || _fog.Explored.Contains(_lairCell);
        }
    }

    private (Vector2 Center, float Radius) LairObstacle
    {
        get
        {
            // Le rocher est derrière la gueule, elle-même au centre de la dalle.
            Vector3 way = Grid.CellToWorld(_settlements[0].Cell) - Grid.CellToWorld(_lairCell);
            Vector3 at = Grid.CellToWorld(_lairCell) - ((way with { Y = 0f }).Normalized() * 2.2f);
            return (new Vector2(at.X, at.Z), 2.6f);
        }
    }

    private Offer? LairOffer(Vector3 hero)
        => _lairView is { Visible: true } hole && _living?.Camp?.Cell == _lairCell && Flat2(hole.GlobalPosition - hero).Length() <= LairReach
            ? new Offer("descendre dans le repaire", OpenLair, ContourKind.Attack, hole)
            : null;

    private void OpenLair()
    {
        if (_living?.Camp is not { } camp)
        {
            return;
        }

        StopWalking();
        bool paid = _guild.ActiveQuests.Any(q => q.Id == camp.QuestId && !_guild.IsUnsigned(q.Id));
        string warning = $"Ça sent la suie et le ragoût. Des voix, tout en bas : {(camp.Strength >= 6 ? "ils sont nombreux" : "une poignée")}.";
        _choiceMenu.Open("Un trou dans le talus", paid ? warning : $"{warning}\nLa guilde paierait sûrement pour qu'on s'en occupe. Tu n'as pas pris ce papier.", () => new List<MenuChoice>
        {
            new("DESCENDRE", () =>
            {
                _ = ThroughTheDoor(EnterDen);
                return null;
            }, _stamina.CanEngage, "On peut remonter à tout moment. Ceux qui restent garderont leurs places."),
        }, "banner_choice");
    }

    // ───────────────────────────── Dedans ─────────────────────────────

    private void EnterDen()
    {
        if (InDen || _living?.Camp is not { } camp || Catalog.Living is not { Thug: { } thug, Chief: { } chief } data)
        {
            return;
        }

        StopWalking();
        LeaveHorse();
        HideGroundMark();
        _denBack = _heroView.GlobalPosition;
        _denCleared = false;
        _hoard = 0;
        _den = DenView.Create(DenPlan.For(Seed, camp.Number, camp.Strength), Grid.CellToWorld(camp.Cell));
        AddChild(_den);
        int index = 0;
        foreach (DenRoom room in _den.Plan.Rooms)
        {
            for (int i = 0; i < room.Guards.Count; i++)
            {
                bool boss = room.Lair && i == 0;
                MonsterResource who = boss ? chief : index++ % 3 == 2 && data.Archer is { } archer ? archer : thug;
                WorldMonster man = Outlaw(who, camp, alone: false);
                man.View.SnapTo(_den.At(room.Guards[i]));
                man.View.FaceNow(_den.At(room.Center + ((room.Center - room.Guards[i]) * 3f)));
                _guards.Add((man, room, room.Guards[i]));
            }
        }

        Sun.Visible = false;
        Grid.Visible = false;
        _campfire.Visible = false;
        Camera.Environment = _den.Air;
        _atmosphere.Indoors = true;
        _heroView.SnapTo(_den.At(_den.Plan.Entrance));
        _heroView.FaceNow(_den.At(Vec2.Zero));
        CameraRig.RestoreYaw(0f);
        CameraRig.SnapTo(_heroView.GlobalPosition);
        CameraRig.ZoomTo(HallZoom);
        Log.Info(LogCategory, $"Descente dans le repaire {camp.Number} : {_guards.Count} bandits.");
    }

    private void LeaveDen()
    {
        if (_den is not { } den)
        {
            return;
        }

        if (_denCleared && _hoard > 0)
        {
            // Personne ne remonte en oubliant le coffre.
            OpenHoard();
        }

        foreach ((WorldMonster man, _, _) in _guards)
        {
            man.View.QueueFree();
        }

        _guards.Clear();
        den.QueueFree();
        _den = null;
        _atmosphere.Indoors = false;
        Camera.Environment = null;
        Sun.Visible = true;
        Grid.Visible = true;
        _campfire.Visible = true;
        StopWalking();
        _heroView.SnapTo(Grid.OnGround(_denBack));
        CameraRig.SnapTo(_heroView.GlobalPosition);
        CameraRig.ZoomTo(ExplorationZoom);
        _engageAllowedAt = _time + EngageCooldown;
        RefreshFog(force: true);
        RefreshLair();
        SaveNow();
        Log.Info(LogCategory, "Retour à la surface.");
    }

    /// <summary>Un bandit hors des populations : il n'existe que pour ce repaire, ou cette embuscade.</summary>
    /// <param name="data">Lequel.</param>
    /// <param name="camp">Son repaire : les bandits d'une région s'endurcissent à chaque fois qu'on les chasse.</param>
    /// <param name="alone">Il rôde dans le monde ; sinon, l'appelant le tient.</param>
    /// <param name="home">Sa dalle, s'il rôde.</param>
    private WorldMonster Outlaw(MonsterResource data, BanditCamp camp, bool alone, HexCoord? home = null)
    {
        SpawnMonster(data, home ?? _heroCell);
        WorldMonster man = _monsters[^1];
        man.LevelBonus = System.Math.Clamp(camp.Number - 1, 0, 6);
        man.Hp = man.MaxHp;
        if (!alone)
        {
            _monsters.Remove(man);
            man.View.Visible = true;
        }

        return man;
    }

    private void TickDen(float delta)
    {
        if (_den is not { } den)
        {
            return;
        }

        FollowPointer();
        Vector3 desired = DesiredVelocity();
        float change = desired.LengthSquared() >= _heroVelocity.LengthSquared() ? HeroAcceleration : HeroBraking;
        _heroVelocity = _heroVelocity.MoveToward(desired, change * delta);
        if (_heroVelocity.LengthSquared() > 1e-4f)
        {
            Vec2 from = den.On(_heroView.GlobalPosition);
            Vec2 to = den.Plan.Step(from, new Vec2(_heroVelocity.X, _heroVelocity.Z) * delta);
            float moved = Vec2.Distance(from, to);
            _stuckFor = moved < _heroVelocity.Length() * delta * 0.25f ? _stuckFor + delta : 0;
            if (_stuckFor > 0.4 && _heroRoute.Count > 0)
            {
                Arrive();
            }

            if (moved > 1e-3f)
            {
                _heroView.GlobalPosition = den.At(to);
                _heroView.FaceTowards(den.At(to) + _heroVelocity);
            }
        }

        // On entre dans une salle sans se cacher : ils frappent les premiers.
        if (_time >= _engageAllowedAt && _guards.Where(g => Gap(g.Man) < GuardSight).Select(g => g.Man).FirstOrDefault() is { } watcher)
        {
            FightRoom(watcher, surprise: false);
        }
    }

    private float Gap(WorldMonster man) => Flat2(man.View.GlobalPosition - _heroView.GlobalPosition).Length();

    /// <summary>Toute la salle se bat ensemble.</summary>
    private void FightRoom(WorldMonster trigger, bool surprise)
    {
        DenRoom room = _guards.First(g => g.Man == trigger).Room;
        List<WorldMonster> pack = _guards.Where(g => g.Room == room).Select(g => g.Man).OrderBy(m => m == trigger ? 0 : 1).ToList();
        TryEngage(heroHasInitiative: surprise, trigger, foes: pack);
    }

    /// <summary>Clic dans le souterrain : le héros marche tout droit vers ce point.</summary>
    private void ClickDen()
    {
        Vector2 mouse = GetViewport().GetMousePosition();
        if (DenPoint(mouse) is not { } point)
        {
            return;
        }

        _heroRoute.Clear();
        _heroRoute.Add(point);
        _onArrival = null;
        _chased = null;
        _stuckFor = 0;
        _pressedAt = _time;
        CameraRig.FollowTarget = _heroView;
    }

    private Vector3? DenPoint(Vector2 mouse)
    {
        Vector3 from = Camera.ProjectRayOrigin(mouse), way = Camera.ProjectRayNormal(mouse);
        return Mathf.Abs(way.Y) < 0.01f || (TavernView.Depth - from.Y) / way.Y is not (> 0f and < 200f and var far) ? null : from + (way * far);
    }

    private Offer? DenOffer(Vector3 hero)
    {
        DenView den = _den!;
        if (_guards.Where(g => Gap(g.Man) < SurpriseReach && den.Plan.RoomAt(den.On(hero)) is var here && (here == g.Room || Gap(g.Man) < GuardSight + 2f)).OrderBy(g => Gap(g.Man)).Select(g => g.Man).FirstOrDefault() is { } prey)
        {
            return new Offer(_stamina.CanEngage ? $"surprendre {prey.DisplayName}  ·  niv. {prey.Level}" : "tu es trop épuisé pour surprendre qui que ce soit", () => FightRoom(prey, surprise: _stamina.CanEngage), ContourKind.Attack, prey.View);
        }

        if (_denCleared && _hoard > 0 && den.Chest is { } chest && Flat2(chest.GlobalPosition - hero).Length() < 2.6f)
        {
            return new Offer("ouvrir le coffre du chef", OpenHoard, ContourKind.Collect, chest);
        }

        return Vec2.Distance(den.On(hero), den.Plan.Entrance) < 1.9f ? new Offer("remonter à l'air libre", () => _ = ThroughTheDoor(LeaveDen), ContourKind.Use) : null;
    }

    private void OpenHoard()
    {
        int copper = _hoard;
        _hoard = 0;
        _purse.Earn(copper);
        IReadOnlyDictionary<string, int> found = Loot.RollTable(_ruinDrops, _inventory, Draw.For(Seed, "hoard", _lairCell.Q, _lairCell.R, copper));
        Game.Instance.Audio.Play(Sfx.Coins);
        Hud.Flash("LE COFFRE DU CHEF", "Tout ce que la route a perdu : " + string.Join(", ", found.Select(f => $"{ItemName(f.Key)} ×{f.Value}").Append(Coins.Text(copper))), 3.2);
        RefreshExplorationHud();
        SaveNow();
    }

    /// <summary>Un combat du repaire est fini : les morts restent morts tant qu'on ne remonte pas.</summary>
    private void SettleDen(CombatSession session, IReadOnlyDictionary<Combatant, WorldMonster> foes)
    {
        if (_den is not { } den || _living is not { } living)
        {
            return;
        }

        int fallen = 0;
        bool chief = false;
        foreach ((Combatant combatant, WorldMonster man) in foes)
        {
            int at = _guards.FindIndex(g => g.Man == man);
            if (at < 0)
            {
                continue;
            }

            if (combatant.IsAlive && !combatant.HasFled)
            {
                man.View.SnapTo(den.At(_guards[at].Post));
                man.View.Visible = true;
                continue;
            }

            fallen++;
            chief |= !combatant.IsAlive && man.Data == Catalog.Living!.Chief;
            _guards.RemoveAt(at);
        }

        if (chief && living.Camp is { } camp)
        {
            // Sans leur chef, ceux qui restent ne reviendront pas.
            foreach ((WorldMonster man, _, _) in _guards)
            {
                man.View.QueueFree();
            }

            _guards.Clear();
            _denCleared = true;
            _hoard = 25 + living.DestroyCamp();
            _guild.Record(QuestKind.Raid, camp.QuestId);
            RememberDeed(DeedKind.ClearedLair, "Le repaire des bandits");
            Log.Info(LogCategory, $"Repaire {camp.Number} vidé, {_hoard} cuivre au coffre.");
        }
        else
        {
            living.BanditFell(fallen);
        }

        if (session.Outcome == CombatOutcome.Fled)
        {
            // On ne fuit pas à travers les murs : le héros se retrouve près de l'entrée.
            _heroView.SnapTo(den.At(den.Plan.Entrance));
            CameraRig.SnapTo(_heroView.GlobalPosition);
        }
    }

    /// <summary>Une carte de combat de pierre : ni arbre ni souche sous la terre.</summary>
    private static HexMap CaveArena(HexMap map)
    {
        var cave = new HexMap();
        foreach (HexCoord cell in map.Coords)
        {
            HexCell content = map[cell];
            cave[cell] = new HexCell(HexTerrain.Grass, content.Feature == HexFeature.None ? HexFeature.None : HexFeature.Rock, content.Height);
        }

        return cave;
    }
}
