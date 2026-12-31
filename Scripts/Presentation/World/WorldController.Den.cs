using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.Town;
using Isekai.Presentation.UI;
using Isekai.Simulation.Journal;
using Isekai.Simulation.World;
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

    /// <summary>Les torches éclairent mal : on s'y voit de moins loin qu'en plein jour.</summary>
    private const float DenDarkness = 0.45f;

    /// <summary>Une salle, un couloir : personne ne voit plus loin que cela sous terre.</summary>
    private const float DenSight = 11f;

    /// <summary>Sans lampes, on doit pouvoir les surprendre aussi : ils ne voient pas arriver une lanterne de plus loin.</summary>
    private const float DimSight = 7f;

    /// <summary>L'alarme donnée, ils sont sur le héros après ce temps.</summary>
    private const double AlarmSeconds = 0.9;

    private readonly List<(WorldMonster Man, DenRoom Room, DenPost Post)> _guards = new();
    private WorldMonster? _denAlarm;
    private double _denRushAt;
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
            _lairView.GlobalPosition = LairSpot;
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

    /// <summary>Un coin plat de la dalle : le trou ne doit pas dépasser d'un talus.</summary>
    private Vector3 LairSpot => Grid.SetDown(Grid.CellToWorld(_lairCell), 4f, 3.5f);

    private (Vector2 Center, float Radius) LairObstacle
    {
        get
        {
            // Le rocher est derrière la gueule, elle-même au centre de la dalle.
            Vector3 way = Grid.CellToWorld(_settlements[0].Cell) - LairSpot;
            Vector3 at = LairSpot - ((way with { Y = 0f }).Normalized() * 2.2f);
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
        bool paid = _guild.ActiveQuests.Any(q => q.Id == camp.QuestId);
        string warning = $"Ça sent la suie et le ragoût. Des voix, tout en bas : {(camp.Strength >= 6 ? "ils sont nombreux" : "une poignée")}.";
        _choiceMenu.Open("Un trou dans le talus", paid ? warning : $"{warning}\nLa guilde paierait sûrement pour ça.", () => new List<MenuChoice>
        {
            new("DESCENDRE", () =>
            {
                _ = ThroughTheDoor(EnterDen);
                return null;
            }, _stamina.CanEngage, "On peut remonter à tout moment. Les bandits encore debout t'attendront."),
        }, "banner_choice");
    }

    // ───────────────────────────── Dedans ─────────────────────────────

    private void EnterDen()
    {
        if (InDen || _living?.Camp is not { } camp || Catalog.Living is not { Thug: { } thug, Chief: { } chief } data)
        {
            return;
        }

        GetReadyToDescend();
        _den = DenView.Create(DenPlan.For(Seed, camp.Number, camp.Strength), Grid.CellToWorld(camp.Cell));
        int index = 0;
        foreach (DenRoom room in _den.Plan.Rooms)
        {
            for (int i = 0; i < room.Guards.Count; i++)
            {
                bool boss = room.Lair && i == 0;
                MonsterResource who = boss ? chief : index++ % 3 == 2 && data.Archer is { } archer ? archer : thug;
                WorldMonster man = Outlaw(who, camp, alone: false);
                _guards.Add((man, room, room.Guards[i]));
            }
        }

        AddChild(_den);
        _guards.ForEach(g => TakePost(g.Man, g.Post));
        SettleBelow(_den);
        AnnounceDescent(new DenAddress(null, DenStyle.Bandits, camp.Number, camp.Strength), "Le repaire des bandits", camp.Cell);
        Note(NoteKind.Dungeon, $"Descente : repaire de bandits {camp.Number}");
        Log.Info(LogCategory, $"Descente dans le repaire {camp.Number} : {_guards.Count} bandits.");
    }

    private void GetReadyToDescend()
    {
        StopWalking();
        LeaveHorse();
        HideGroundMark();
        _denBack = _heroView.GlobalPosition;
        _denCleared = false;
        _hoard = 0;
    }

    /// <summary>Sous terre, on voit par-dessus l'épaule du héros : plus loin, on voyait le vide entre les murs.</summary>
    private const float DenZoom = 4f;

    /// <summary>Le monde d'en haut s'éteint, le héros est au pied des marches.</summary>
    private void SettleBelow(DenView den)
    {
        _denAlarm = null;
        RefreshVillagersVisibility();
        Sun.Visible = false;
        Grid.Visible = false;
        _campfire.Visible = false;
        Camera.Environment = den.Air;
        _atmosphere.Indoors = true;
        _heroView.SnapTo(den.At(den.Plan.Entrance));
        _heroView.FaceNow(den.At(Vec2.Zero));
        CameraRig.RestoreYaw(0f);
        CameraRig.SnapTo(_heroView.GlobalPosition);
        CameraRig.Shoulder = true;
        CameraRig.ZoomTo(DenZoom);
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
        ClearShades();
        den.QueueFree();
        _den = null;
        _lostBag = null;
        _heroView.CarriesLantern = false;
        ClearStray();
        BringCrewUp();
        ShareOutingCards();
        BringGuestUp();
        if (OnAFloor && _dungeon is { } floor)
        {
            // Un étage n'existe que le temps d'une sortie.
            _living?.Depths.Forget(floor.Data.Id);
        }

        if (!OnAFloor && _dungeon is { } quit)
        {
            _living?.Depths.Leave(LandOf(quit), PlaySeconds);
        }

        SettleOuting();
        _dungeon = null;
        RefreshVillagersVisibility();
        _atmosphere.Indoors = false;
        Camera.Environment = null;
        Sun.Visible = true;
        Grid.Visible = true;
        _campfire.Visible = true;
        StopWalking();
        _heroView.SnapTo(Grid.OnGround(_denBack));
        CameraRig.SnapTo(_heroView.GlobalPosition);
        CameraRig.Shoulder = false;
        CameraRig.ZoomTo(ExplorationZoom);
        _engageAllowedAt = _time + EngageCooldown;
        RefreshFog(force: true);
        RefreshLair();
        SaveNow();
        Note(NoteKind.Dungeon, "Retour à la surface");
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

        if (_fightBelow)
        {
            // L'invité attend l'issue du combat que mène l'hôte.
            _heroVelocity = Vector3.Zero;
            WalkShades(den, delta);
            return;
        }

        if (TickLeap(delta))
        {
            // En plein bond, rien ni personne ne l'arrête : la salle réagit quand il retombe.
            if (_combat is null)
            {
                CarryLight(den);
            }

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

        WalkCrew(den, delta);
        WalkDelver(den, delta);
        WalkShades(den, delta);
        WatchDen(den, delta);
        CarryLight(den);
    }

    /// <summary>
    /// Dans un souterrain sans lampes, ceux qui descendent portent la lanterne du porche : ils allument les braseros en
    /// passant, et l'on ne dessine que ceux qu'ils éclairent.
    /// </summary>
    private void CarryLight(DenView den)
    {
        if (!den.Dim)
        {
            return;
        }

        List<UnitView> bearers = _shades.Values.Where(s => s.Guard is null).Select(s => s.View).Append(_heroView).ToList();
        if (_delver is { Party.Members: { Count: > 0 } members })
        {
            bearers.Add(members[0].View);
        }

        bearers.ForEach(b => b.CarriesLantern = true);
        List<Vec2> lights = bearers.Select(b => den.On(b.GlobalPosition)).ToList();
        foreach (Vector3 fire in den.Kindle(lights))
        {
            Game.Instance.Audio.PlayAt(Sfx.CastFire, fire, -2f, 0.8f);
        }

        foreach (UnitView dweller in _guards.Select(g => g.Man.View).Concat(_shades.Values.Where(s => s.Guard is not null).Select(s => s.View)))
        {
            dweller.Visible = den.Shows(den.On(dweller.GlobalPosition), lights);
        }
    }

    /// <summary>Un bandit reprend ce qu'il faisait.</summary>
    private void TakePost(WorldMonster man, DenPost post)
    {
        man.Errand.Clear();
        man.NoiseAt = null;
        man.View.SnapTo(_den!.At(post.At));
        man.View.FaceNow(_den.At(post.At + DenPlan.Forward(post.LooksAt(_time))));
        man.View.Posture = post.Task switch
        {
            DenTask.Dice => "Sit_Dice",
            DenTask.Drink => "Sit_Drink",
            DenTask.Doze => "Sit_Doze",
            DenTask.Rummage => "Gather",
            _ => null,
        };
    }

    /// <summary>
    /// Chacun a ses yeux et ses oreilles, comme dehors (<see cref="Stalking"/>) : tant que personne ne donne l'alarme, on
    /// peut passer dans leur dos et frapper le premier. Qu'un seul voie le héros, et toute la salle se jette sur lui.
    /// </summary>
    private void WatchDen(DenView den, float delta)
    {
        if (_denAlarm is { } leader)
        {
            if (_time >= _denRushAt)
            {
                _denAlarm = null;
                FightRoom(leader, surprise: false);
            }

            return;
        }

        List<(Vector3 At, HeroPace Pace)> intruders = Intruders(den).ToList();
        bool safe = _time < _engageAllowedAt;
        foreach ((WorldMonster man, DenRoom room, DenPost post) in _guards)
        {
            Vector3 toHero = (_heroView.GlobalPosition - man.View.GlobalPosition) with { Y = 0f };
            float distance = toHero.Length();
            Vec2 here = den.On(man.View.GlobalPosition);
            bool clear = den.Plan.Sees(here, den.On(_heroView.GlobalPosition));
            Senses senses = post.Task == DenTask.Doze ? SensesOf(man).Asleep() : SensesOf(man);
            senses = senses with { SightRange = Mathf.Min(senses.SightRange, den.Dim ? DimSight : DenSight) };
            // Descendus à deux, le plus voyant des deux donne l'éveil.
            Perception felt = default;
            Vector3 noticed = _heroView.GlobalPosition;
            foreach ((Vector3 intruder, HeroPace pace) in intruders)
            {
                Perception sensed = NoticeBelow(den, man, here, senses, intruder, pace);
                if (!safe && sensed.Rate > felt.Rate)
                {
                    felt = sensed;
                    noticed = intruder;
                }
            }

            bool spotted = man.Awareness.Tick(felt.Rate, delta, man.Data.Memory, felt.Ceiling);
            ShowAwareness(man, clear && man.View.Visible ? distance : float.MaxValue, senses);
            if (spotted)
            {
                Alarm(man, room, noticed);
                return;
            }

            if (man.Awareness.Searching && felt.Loudness > 0f)
            {
                HearBelow(den, man, here, noticed);
            }

            if (man.NoiseAt is not null || man.Errand.Count > 0)
            {
                Investigate(den, man, post, here, delta);
            }
            else if (man.Awareness.Searching)
            {
                man.View.Posture = null;
                man.View.FaceTowards(felt.Rate > 0f ? noticed : _heroView.GlobalPosition);
            }
            else if (!man.Awareness.Suspicious)
            {
                if (man.View.Posture is null && post.Task is not (DenTask.Watch or DenTask.Idle))
                {
                    // Fausse alerte : il retourne à ses affaires.
                    TakePost(man, post);
                }

                man.View.FaceTowards(den.At(post.At + DenPlan.Forward(post.LooksAt(_time))));
            }

            if (!safe && _leap is null && distance < ContactReach && HeroMoving && Mathf.Abs(Flat2(_heroVelocity).AngleTo(Flat2(-toHero))) < 1f)
            {
                FightRoom(man, surprise: true);
                return;
            }
        }
    }

    /// <summary>À quelle vitesse ce garde remarque cet intrus.</summary>
    private static Perception NoticeBelow(DenView den, WorldMonster man, Vec2 here, Senses senses, Vector3 intruder, HeroPace pace)
    {
        Vector3 way = (intruder - man.View.GlobalPosition) with { Y = 0f };
        float distance = way.Length();
        bool clear = den.Plan.Sees(here, den.On(intruder));
        float angle = Mathf.RadToDeg(Mathf.Abs(Flat2(man.View.Forward).AngleTo(Flat2(way))));
        // À travers un mur, on n'entend rien d'aussi loin.
        return !clear && distance > senses.HearingRange * MuffledReach ? default : Stalking.Perceive(senses, distance, angle, pace, clear, DenDarkness);
    }

    /// <summary>Un bruit qui tourne aux coins porte un peu moins loin.</summary>
    private const float MuffledReach = 1.6f;

    /// <summary>Il n'a rien vu, mais il a entendu : il va voir. Le bruit, pas le héros : qui se tait et s'écarte n'y est plus.</summary>
    private void HearBelow(DenView den, WorldMonster man, Vec2 here, Vector3 noise)
    {
        man.NoiseUntil = _time + Stalking.InquirySeconds;
        if (man.NoiseAt is { } known && known.DistanceTo(noise) < 1.5f)
        {
            return;
        }

        if (man.NoiseAt is null)
        {
            PopMark(man);
            Log.Info(LogCategory, $"{man.DisplayName} a entendu quelque chose et va voir.");
        }

        man.View.Posture = null;
        man.NoiseAt = noise;
        man.Errand.Clear();
        man.Errand.AddRange(den.Plan.Route(here, den.On(noise)));
    }

    /// <summary>Il marche jusqu'au bruit, regarde d'un côté puis de l'autre, et retourne à ce qu'il faisait.</summary>
    private void Investigate(DenView den, WorldMonster man, DenPost post, Vec2 here, float delta)
    {
        if (man.Errand.Count > 0)
        {
            Vec2 way = man.Errand[0] - here;
            float left = way.Length();
            float stride = (man.NoiseAt is null ? InquirySpeed * 0.7f : InquirySpeed) * delta;
            if (left <= Mathf.Max(stride, 0.15f))
            {
                man.Errand.RemoveAt(0);
                if (man.Errand.Count == 0 && man.NoiseAt is null)
                {
                    TakePost(man, post);
                }

                return;
            }

            Vec2 next = den.Plan.Step(here, way / left * stride);
            if (Vec2.Distance(here, next) > stride * 0.2f)
            {
                man.View.GlobalPosition = den.At(next);
                man.View.FaceTowards(den.At(next + way));
                return;
            }

            // Bloqué par un meuble : c'est d'ici qu'il regardera.
            man.Errand.Clear();
        }

        Vector3 noise = man.NoiseAt ?? man.View.GlobalPosition;
        Vector3 toNoise = (noise - man.View.GlobalPosition) with { Y = 0f };
        Vector3 ahead = toNoise.Length() > 0.3f ? toNoise.Normalized() : man.View.Forward;
        if (man.NoiseAt is not null && _time < man.NoiseUntil)
        {
            // Arrivé : trois secondes, pas plus.
            man.NoiseUntil = System.Math.Min(man.NoiseUntil, _time + LookSeconds);
            man.View.FaceTowards(man.View.GlobalPosition + (toNoise.Length() > 0.3f ? ahead.Rotated(Vector3.Up, Mathf.Sin((float)_time * 1.6f) * 1.4f) : ahead.Rotated(Vector3.Up, 0.6f * delta)));
            return;
        }

        man.NoiseAt = null;
        man.Errand.AddRange(den.Plan.Route(here, post.At));
        if (man.Errand.Count == 0)
        {
            TakePost(man, post);
        }
    }

    private const double LookSeconds = 3;

    /// <summary>Un cri, et toute la salle est debout.</summary>
    private void Alarm(WorldMonster man, DenRoom room, Vector3 intruder)
    {
        Log.Info(LogCategory, $"{man.DisplayName} donne l'alarme.");
        _denAlarm = man;
        _denRushAt = _time + AlarmSeconds;
        Game.Instance.Audio.PlayUi(UiSound.Notice);
        Game.Instance.Audio.PlayVoice(man.Data.Visual!.Voice, VoiceCue.Alert, 0f, man.Data.Visual.SoundPitch);
        foreach ((WorldMonster friend, DenRoom where, _) in _guards)
        {
            if (where != room)
            {
                continue;
            }

            friend.Awareness.Alert();
            friend.View.Posture = null;
            friend.View.FaceTowards(intruder);
            ShowAwareness(friend, 0f, SensesOf(friend));
            PopMark(friend);
        }
    }

    private float Gap(WorldMonster man) => Flat2(man.View.GlobalPosition - _heroView.GlobalPosition).Length();

    /// <summary>Toute la salle se bat ensemble.</summary>
    /// <param name="trigger">Celui par qui tout commence.</param>
    /// <param name="surprise">Les héros frappent les premiers.</param>
    /// <param name="pace">Allure de celui qui frappe ; sans elle, celle du héros.</param>
    private void FightRoom(WorldMonster trigger, bool surprise, HeroPace? pace = null)
    {
        DenRoom room = _guards.First(g => g.Man == trigger).Room;
        // Attiré à l'écart par un bruit, puis surpris : personne ne vient l'aider.
        bool alone = surprise && Stalking.IsAlone(Vec2.Distance(_den!.On(trigger.View.GlobalPosition), room.Center), room.Radius, trigger.Awareness.Alerted);
        List<WorldMonster> pack = _guards.Where(g => alone ? g.Man == trigger : g.Room == room).Select(g => g.Man).OrderBy(m => m == trigger ? 0 : 1).ToList();
        pack.ForEach(m => m.View.Posture = null);
        Clash(trigger, first: surprise, pack, pace);
        foreach (WorldMonster man in pack)
        {
            Calm(man);
        }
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
        if (IsGuest)
        {
            return GuestDenOffer(den, hero);
        }

        // Avant les coups : on est venu en douce pour ça.
        if (BagOffer(hero) is { } bag)
        {
            return bag;
        }

        if (!_denCleared && HatchOffer(den, hero) is { } slip)
        {
            return slip;
        }

        if (_denAlarm is null && _guards.Where(g => Gap(g.Man) < SneakReach).OrderBy(g => Gap(g.Man)).Select(g => g.Man).FirstOrDefault() is { } prey)
        {
            return AttackOffer(prey, () => StrikeBelow(prey));
        }

        if (_denCleared && _hoard > 0 && den.Chest is { } chest && Flat2(chest.GlobalPosition - hero).Length() < 2.6f)
        {
            return new Offer(_dungeon is null ? "ouvrir le coffre du chef" : "ouvrir le coffre", OpenHoard, ContourKind.Collect, chest);
        }

        if (HatchOffer(den, hero) is { } hatch)
        {
            return hatch;
        }

        if (NookOffer(den, hero) is { } nook)
        {
            return nook;
        }

        if (CrewOffer(hero) is { } crew)
        {
            return crew;
        }

        return Vec2.Distance(den.On(hero), den.Plan.Entrance) < 1.9f ? new Offer("remonter à l'air libre", () => _ = ThroughTheDoor(LeaveDen), ContourKind.Use, den.WayOut!) { Detail = AtStake() } : null;
    }

    private void OpenHoard()
    {
        if (_dungeon is { } dungeon)
        {
            OpenDungeonChest(dungeon);
            return;
        }

        int copper = _hoard;
        _hoard = 0;
        SeededRandom random = Draw.For(Seed, "hoard", _lairCell.Q, _lairCell.R, copper);
        bool shared = _delver is not null;
        (copper, SortedDictionary<string, int> found) = ShareChest("LE COFFRE DU CHEF", copper, Loot.RollTable(_ruinDrops, new Inventory(), random), random);
        Game.Instance.Audio.Play(Sfx.Coins);
        Hud.Flash("LE COFFRE DU CHEF", (shared ? "Ta part de ce que la route a perdu : " : "Tout ce que la route a perdu : ") + string.Join(", ", found.Select(f => $"{ItemName(f.Key)} ×{f.Value}").Append(Coins.Text(copper))), 3.2);
        RefreshExplorationHud();
        SaveNow();
    }

    /// <summary>Un combat du repaire est fini : les morts restent morts tant qu'on ne remonte pas.</summary>
    private void SettleDen(CombatSession session, IReadOnlyDictionary<Combatant, WorldMonster> foes)
    {
        if (_dungeon is not null)
        {
            SettleDungeon(session, foes);
            return;
        }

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
                TakePost(man, _guards[at].Post);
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
            Credit(QuestKind.Raid, camp.QuestId, 1, withFriend: _delver is not null);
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
}
