using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.UI;
using Isekai.Presentation.Hands;
using Isekai.Presentation.Town;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Saves;
using Isekai.Simulation.Town;

namespace Isekai.Presentation.World;

/// <summary>
/// Le hall de la guilde et la taverne, vus du monde (notes de conception §10.5) : entrer, sortir, le
/// tableau de quêtes et ce que les autres aventuriers y prennent.
/// </summary>
/// <remarks>
/// Pendant la visite, le héros est toujours « dans le hameau » pour les règles : le monde reste figé.
/// Seule la salle vit, avec l'heure et les habitants.
/// </remarks>
public partial class WorldController
{
    private const float HallZoom = 8.5f;

    /// <summary>Écart entre deux salles, sous le hameau.</summary>
    private const float RoomSpacing = 60f;

    /// <summary>Le héros hésite : passé ce délai devant le tableau, quelqu'un d'autre se sert.</summary>
    private const double OtherHandDelay = 30.0;

    private readonly Simulation.Common.SeededRandom _boardRandom = new(System.Environment.TickCount);

    /// <summary>La salle où se trouve le héros (<c>null</c> : dehors).</summary>
    private RoomView? _room;
    private QuestFates _fates = new();
    private HandMarks _marks = new();

    /// <summary>Groupes rentrés pendant qu'on était dehors : on les trouvera attablés, moins nombreux.</summary>
    private readonly List<(Expedition Trip, double At)> _backLately = new();
    private double _otherHandAt;
    private bool _changingRoom;
    private bool _headToGuild;
    private ColorRect _curtain = null!;

    /// <summary>Temps de la vie du hall. « --rush » (développement) : les groupes se décident plus vite.</summary>
    private double HallTime => _time * _hallRush;

    private readonly double _hallRush = OS.GetCmdlineUserArgs().Contains("--rush") ? 8 : 1;

    /// <summary>Scène de l'intérieur du hall.</summary>
    [ExportGroup("Village")]
    [Export]
    public PackedScene? GuildHallScene { get; set; }

    /// <summary>Le héros est dans un bâtiment : hall de la guilde, taverne ou maison.</summary>
    private bool Indoors => _room is not null;

    /// <summary>Le héros est dans le hall de la guilde.</summary>
    private bool InGuild => _room is not null && _room == Hall;

    /// <summary>Les salles où l'on boit.</summary>
    private IEnumerable<TavernView> Taverns => new[] { Hall, Tavern }.OfType<TavernView>();

    /// <summary>Tous les intérieurs du village.</summary>
    private IEnumerable<RoomView> Rooms => Taverns.Concat<RoomView>(Houses).Concat(BackRooms);

    /// <summary>La salle d'un lieu d'emploi du temps (« guild », « tavern »), s'il est à l'intérieur.</summary>
    private TavernView? RoomOf(string? place) => place switch { "guild" => Hall, "tavern" => Tavern ?? Hall, _ => null };

    /// <summary>La porte d'une salle, vue du hameau.</summary>
    private Vector3 DoorOf(RoomView room) => Hamlet!.PlacePosition((ParentOf(room) ?? room) == Hall ? "hall_door" : ParentOf(room) is not null ? "tavern_door" : room is HouseView house ? house.Place : "tavern_door", 0);

    /// <summary>Le noir qui cache les changements de lieu.</summary>
    private void HangCurtain()
    {
        var layer = new CanvasLayer { Name = "Curtain", Layer = 20 };
        AddChild(layer);
        _curtain = new ColorRect { Color = new Color(0.01f, 0.01f, 0.02f, 0f), MouseFilter = Control.MouseFilterEnum.Ignore };
        layer.AddChild(_curtain);
        _curtain.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
    }

    private void PlaceGuildHall()
    {
        if (_here is not { } here || Hamlet is null || GuildHallScene?.Instantiate() is not GuildHallView hall)
        {
            Log.Error(LogCategory, "Scène du hall de la guilde manquante.");
            return;
        }

        here.Hall = hall;
        hall.DecorSeed += here.Index * 11;
        PlaceRoom(hall, "GuildHall", 0f, System.Array.Empty<UnitVisualResource>());
        hall.Board.Read = ReadPaper;
        hall.Board.Take = TakeQuest;
        hall.Board.Wear = () => HeroHands;
        hall.Board.Membership = () => _guild;
        hall.Board.Closed += () =>
        {
            _heroView.Visible = true;
            Hud.Visible = true;
            RefreshObjective();
        };
        hall.Crowd.PaperTaken += size => OtherTakesPaper(size);

        if (Village?.Tavern is { } data && data.Room?.Instantiate() is TavernView tavern)
        {
            // Le décor et les airs sont ceux de cette taverne-là, pas de la salle.
            tavern.DecorSeed = data.DecorSeed;
            tavern.Repertoire = data.Repertoire;
            here.Tavern = tavern;
            PlaceRoom(tavern, "Tavern", RoomSpacing, data.Locals);
        }

        PlaceHouses();
        PlaceBackRooms();
    }

    /// <summary>Pose un intérieur loin sous le hameau, à côté des autres, et le branche au monde.</summary>
    private void PlaceRoom(RoomView room, string name, float aside)
    {
        room.Name = name;
        room.Position = Hamlet!.Position with { Y = RoomView.Depth } + (Vector3.Right * aside);
        // Pas sous la grille : elle est cachée pendant la visite.
        AddChild(room);
        room.Walker.Habits = _habits;
        room.Walker.IsPaused = () => MenuOpen || _changingRoom;
        room.Walker.People = () => PeopleIn(room);
        room.Walker.PersonModel = VillagerModel;
        room.Walker.Interacted += OnHamletInteraction;
    }

    private void PlaceRoom(TavernView room, string name, float aside, IReadOnlyList<UnitVisualResource> locals)
    {
        PlaceRoom(room, name, aside);
        room.Crowd.SetUp(room, Parties.SelectMany(p => p.Members).Concat(Catalog.Companions).Select(m => m.Visual).OfType<UnitVisualResource>().Distinct().ToList(), locals);
        room.Crowd.FightOver += SettleBet;
        room.Bard.Verse = Verse;
        room.Crowd.Others = () => Villagers.Where(v => v.View.Speed > 0.2f && room.Near(v.View.GlobalPosition)).Select(v => v.View.GlobalPosition).Append(_heroView.GlobalPosition);
    }

    // ───────────────────────────── Entrer et sortir ─────────────────────────────

    /// <summary>Un court passage au noir cache le changement de lieu.</summary>
    private async Task ThroughTheDoor(Action change)
    {
        if (_changingRoom)
        {
            return;
        }

        _changingRoom = true;
        Game.Instance.Audio.Play(Sfx.StepWood, 2f, 0.6f);
        await Curtain(1f, 0.22);
        change();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await Curtain(0f, 0.4);
        _changingRoom = false;
    }

    private SignalAwaiter Curtain(float alpha, double seconds)
    {
        Tween tween = CreateTween();
        tween.TweenProperty(_curtain, "color:a", alpha, seconds);
        return ToSignal(tween, Tween.SignalName.Finished);
    }

    private void EnterRoom(RoomView? room)
    {
        if (room is null || Hamlet is null || Indoors)
        {
            return;
        }

        if (!InHamlet)
        {
            _here!.Welcomed = true;
            EnterHamlet();
        }

        ulong started = Time.GetTicksMsec();
        Hamlet.Walker.Leave();
        _room = room;
        Grid.Visible = false;
        _campfire.Visible = false;
        Sun.Visible = false;
        if (InGuild)
        {
            RefreshBoard();
        }

        if (room is HouseView home && IsOwnHouse(home))
        {
            RecallMementos();
            DressHome(home);
        }

        room.Enter(_heroView, CameraRig, Camera, HallTime, WorldHour);
        if (InGuild)
        {
            foreach ((Expedition trip, double at) in _backLately.Where(b => _time - b.At < 240))
            {
                Hall!.Crowd.Return(trip.Size, trip.Survivors, HallTime, alreadySeated: true);
            }

            _backLately.Clear();
        }
        else if (room == Tavern && _here is { TavernSeen: false } here)
        {
            here.TavernSeen = true;
            Hud.Flash(Village!.Tavern!.Name.ToUpperInvariant(), Village.Tavern.Welcome, 2.8);
        }

        CameraRig.FollowTarget = _heroView;
        CameraRig.Confine = room.Confine;
        CameraRig.ZoomTo(room is HouseView ? HouseZoom : HallZoom);
        _atmosphere.Indoors = true;
        _questPanel?.Recall();
        RefreshObjective();
        string crowd = room is TavernView tavern ? $" : {tavern.Crowd.Count} clients, décor {tavern.Decor.Count} objets" : string.Empty;
        Log.Info(LogCategory, $"Entrée dans une salle ({room.Name}){crowd} ({Time.GetTicksMsec() - started} ms).");
    }

    private void LeaveRoom()
    {
        if (_room is not { } room || Hamlet is null)
        {
            return;
        }

        room.Leave(Camera);
        _room = null;
        _questPanel?.Recall();
        // La bagarre se finit sans nous : on n'a pas vu qui a gagné, les paris sont rendus.
        SettleBet(-1);
        CameraRig.Confine = null;
        _atmosphere.Indoors = false;
        Grid.Visible = true;
        _campfire.Visible = true;
        Sun.Visible = true;
        _heroView.SnapTo(DoorOf(room));
        _heroView.FaceNow(Hamlet.PlacePosition("square", 0));
        CameraRig.ZoomTo(HamletZoom);
        CameraRig.FaceClear(_heroView.GlobalPosition, Hamlet.Rotation.Y + Mathf.Pi, Hamlet.PlacePosition("square", 0));
        CameraRig.SnapTo(_heroView.GlobalPosition);
        Hamlet.Walker.Enter(_heroView, CameraRig, Camera);
        RefreshObjective();
        SaveNow();
        Log.Info(LogCategory, $"Sortie de la salle ({room.Name}).");
    }

    /// <summary>De n'importe où, le héros se retrouve dans le hall (fin de la formation, réveil).</summary>
    private void ArriveInHall() => ArriveIn(Hall);

    private void ArriveIn(RoomView? room)
    {
        if (room is null || Hamlet is null)
        {
            return;
        }

        StopWalking();
        _heroCell = VillageCell;
        RefreshChunks();
        _heroView.SnapTo(DoorOf(room));
        RefreshFog(force: true);
        EnterRoom(room);
        RefreshExplorationHud();
        SaveNow();
    }

    /// <summary>Options de développement « --hall=x,z,lacet » et « --tavern=x,z,lacet ».</summary>
    private void StandIn(RoomView? room, string option)
    {
        if (room is null || !option.Contains('='))
        {
            return;
        }

        float[] place = option.Split('=')[1].Split(',').Select(v => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        _heroView.SnapTo(room.ToGlobal(new Vector3(place[0], 0f, place[1])));
        CameraRig.RestoreYaw(Mathf.DegToRad(place.ElementAtOrDefault(2)));
        CameraRig.SnapTo(_heroView.GlobalPosition);
        if (place.Length > 3)
        {
            // Quatrième nombre : la distance de la caméra ; on regarde la salle, sans le héros.
            _heroView.Visible = false;
            Hud.Visible = false;
            CameraRig.MinDistance = place[3];
            CameraRig.ZoomTo(place[3]);
        }
    }

    /// <summary>Hilda conduit la recrue à la guilde, une fois la conversation finie.</summary>
    private void FollowToGuild()
    {
        if (!_headToGuild || MenuOpen || _combat is not null)
        {
            return;
        }

        _headToGuild = false;
        _ = ThroughTheDoor(() =>
        {
            ArriveInHall();
            Hud.Flash("HALL DE LA GUILDE", $"{InstructorName} pousse la porte et te laisse là : « Le tableau est au fond. À toi de choisir. »", 3.6);
        });
    }

    // ───────────────────────────── Vie de la salle ─────────────────────────────

    private void TickRoom()
    {
        if (_room is null)
        {
            return;
        }

        _room.Walker.SetWalkSpeed(Mathf.Min(HeroSpeed, WalkSpeed));
        _room.SetHour(WorldHour, _atmosphere.Darkness);
        if (_room is TavernView tavern)
        {
            tavern.Crowd.Held = MenuOpen;
            tavern.Crowd.Tick(HallTime, WorldHour);
            if (tavern.Crowd.ForcedBrawl is not null && tavern.Crowd.Fighters.Count > 0)
            {
                // Outil de développement (« --brawl ») : la caméra va voir.
                CameraRig.FollowTarget = tavern.Crowd.Fighters[0];
                CameraRig.ZoomTo(HallZoom * 0.6f);
            }
        }
        else if (_room is HouseView house)
        {
            TickHouse(house);
        }

        if (!MenuOpen)
        {
            foreach (Villager villager in Villagers)
            {
                villager.View.Frozen = false;
            }
        }

        if (Hall is null || !InGuild)
        {
            return;
        }

        if (Board.Day != DayClock.Day(PlaySeconds) && !Hall.Board.IsBusy)
        {
            RefreshBoard();
        }

        if (Hall.Board.IsOpen && _time >= _otherHandAt && !Hall.Board.IsBusy)
        {
            OtherTakesPaper();
        }
    }

    // ───────────────────────────── Tableau ─────────────────────────────

    /// <summary>Regarnit le tableau si un jour a passé, puis montre ses papiers.</summary>
    private void RefreshBoard()
    {
        int day = DayClock.Day(PlaySeconds);
        // Le tirage dépend du jour : recharger une partie ne change pas les quêtes affichées.
        if (Board.Refresh(_guild, _inventory, day, PlaySeconds, new Simulation.Common.SeededRandom((Seed * 31) + day + ((_here?.Index ?? 0) * 7919)), _fates, q => IsPostedHere(q.Id)))
        {
            Hall?.Board.Sweep();
            Log.Info(LogCategory, $"Tableau de quêtes regarni (jour {day}) : {string.Join(", ", Board.Papers.OfType<string>())}.");
        }

        Hall?.Board.Show(Board.Papers);
        if (Hall is not null)
        {
            Hall.Groups.Show(ReadRequests().Select(r => r.Paper).ToList(), Hall.Board.Press);
        }
    }

    private void OpenBoard()
    {
        if (Hall is null || Hall.Board.IsOpen)
        {
            return;
        }

        RefreshBoard();
        _heroView.PlayIdle();
        _heroView.Visible = false;
        // Rien que le tableau et sa main.
        Hud.Visible = false;
        _otherHandAt = _time + OtherHandDelay;
        Hall.Board.Open(Camera);
        RefreshObjective();
    }

    /// <summary>Un autre aventurier se sert, devant nous ou pendant qu'on regarde ailleurs ; son groupe part pour de bon.</summary>
    private void OtherTakesPaper(int size = 0)
    {
        _otherHandAt = _time + OtherHandDelay;
        if (Board.TakenByOther(_guild, _boardRandom) is { } taken)
        {
            Expedition trip = _fates.Depart(taken.Quest, size > 0 ? size : _boardRandom.Next(2, 5), PlaySeconds, _boardRandom);
            Log.Info(LogCategory, $"Un autre groupe a pris « {taken.Quest.Title} » ({trip.Size} aventuriers, retour dans {trip.ReturnsAt - PlaySeconds:0} s).");
            Hall?.Board.TakenByOther(taken.Slot, GroupName(trip.Seed));
        }
    }

    private string GroupName(int seed) => Hall?.Board.Notes.GroupName(seed) ?? "Un groupe";

    /// <summary>
    /// Les groupes partis finissent par rentrer… ou pas (§10.6). Un échec ramène le papier au tableau,
    /// taché et annoté.
    /// </summary>
    private void TickExpeditions()
    {
        // Pendant un geste au tableau, on attend : deux bras au même endroit se gêneraient.
        if (Hall is null || Hall.Board.IsBusy || _fates.Away.Count == 0)
        {
            return;
        }

        List<Expedition> back = _fates.Tick(PlaySeconds).ToList();
        back.ForEach(TellWorld);
        foreach (Expedition trip in back.Where(e => !e.Succeeds))
        {
            Log.Info(LogCategory, $"« {trip.QuestId} » ratée par {GroupName(trip.Seed)} : {trip.Survivors} sur {trip.Size} sont revenus.");
            // Le papier retourne au village d'où il vient, même si le héros est ailleurs.
            Settlement? owner = OwnerOf(trip.QuestId);
            int? slot = owner?.Board.Pin(trip.QuestId) == true ? owner.Board.Papers.ToList().IndexOf(trip.QuestId) : null;
            if (owner != _here)
            {
                continue;
            }

            if (!InGuild)
            {
                _backLately.Add((trip, _time));
                continue;
            }

            Hall.Crowd.Return(trip.Size, trip.Survivors, HallTime, alreadySeated: false);
            if (slot is { } place)
            {
                Hall.Board.PinnedByOther(place, trip.QuestId, trip.Survivors == 0
                    ? $"{GroupName(trip.Seed)} ne sont pas revenus. Elwen remet leur papier au tableau."
                    : $"{GroupName(trip.Seed)} sont rentrés sans avoir fini leur quête.");
            }
        }
    }

    /// <summary>Le héros tombe : la quête qui l'a mené là est perdue, et son papier en garde la trace.</summary>
    private void FailQuest(Simulation.Combat.CombatSession session, Simulation.Combat.Combatant hero)
    {
        HashSet<string> foes = session.Combatants.Where(c => c.Team != hero.Team).Select(c => c.DefinitionId).ToHashSet();
        if (_guild.ActiveQuests.FirstOrDefault(q => ((q.Kind == QuestKind.Hunt && foes.Contains(q.TargetId)) || (q.Kind == QuestKind.Raid && InDen && _dungeon is null) || (q.Kind == QuestKind.Delve && q.TargetId == _dungeon?.Data.Id))) is not { } quest)
        {
            return;
        }

        _guild.Abandon(quest.Id);
        _fates.Mark(quest.Id, QuestFate.HeroFell, _boardRandom.Next(0, 100000));
        OwnerOf(quest.Id)?.Board.Return(quest.Id, _guild);
        _fellLately = true;
        _failedQuest = quest.Title;
        Log.Info(LogCategory, $"Quête perdue avec le combat : {quest.Title}.");
    }

    private string? _failedQuest;

    /// <summary>Les mains du héros telles qu'on les voit : cicatrices, suie, bandage.</summary>
    private HandWear HeroHands => new(_marks.Scars, (float)_marks.Soot(PlaySeconds), _marks.IsBandaged(PlaySeconds) || _heroHp < MaxHeroHp * 0.35f);

    /// <summary>Le héros arrache un papier.</summary>
    /// <returns><c>null</c> si la quête est acceptée, sinon la raison du refus.</returns>
    private string? TakeQuest(string questId)
    {
        if (_guild.Quests.FirstOrDefault(q => q.Id == questId) is not { } quest)
        {
            return "Ce papier n'est plus valable.";
        }

        if (IsGuest && quest.Kind == QuestKind.Inquiry)
        {
            return "Cette affaire est de ton pays à toi : elle t'attendra dans ta partie.";
        }

        ClauseResource? clause = ClauseOf(quest)?.Clause;
        if (!Board.Tear(questId, _guild, _inventory, PlaySeconds))
        {
            return !QuestBoard.IsNear(_guild.Rank, quest.MinRank)
                ? $"Rang {quest.MinRank} : la guilde ne te la confiera pas."
                : $"Tu mènes déjà {_guild.MaxActive} quêtes. Va d'abord en rendre une au comptoir, ou t'en désister.";
        }

        if (clause is not null)
        {
            _clauses.Take(questId, clause.ToDefinition());
        }

        if (quest.Kind == QuestKind.Inquiry && _stories.IsOver(quest.TargetId))
        {
            // Papier rendu après avoir donné un nom : il ne reste qu'à toucher la prime.
            Credit(QuestKind.Inquiry, quest.TargetId, 1, withFriend: false);
        }

        _otherHandAt = _time + OtherHandDelay;
        Log.Info(LogCategory, $"Quête arrachée au tableau : {quest.Title}.");
        RefreshObjective();
        RefreshExplorationHud();
        SaveNow();
        return null;
    }

    /// <summary>Option de développement : un geste au tableau, au ralenti pour la capture d'écran.</summary>
    private async void ShowBoardGesture(string? gesture)
    {
        if (gesture is null || Hall is null)
        {
            return;
        }

        if (gesture == "marked")
        {
            // Des papiers déjà ratés, un de chaque sorte.
            int fate = 0;
            foreach (BoardPaper paper in Hall.Board.Papers.Values.Where(p => p.Text.Doable).OrderBy(p => p.Rest.Length()).Take(5))
            {
                _fates.Mark(paper.Text.Id, (QuestFate)(fate++ % 5), 11 + (fate * 23), 3, 2);
            }

            Hall.Board.Show(Board.Papers);
        }

        await ToSignal(GetTree().CreateTimer(2.5), SceneTreeTimer.SignalName.Timeout);
        if (gesture != "other")
        {
            // Le papier accessible le plus proche du milieu.
            Hall.Board.Choose(Hall.Board.Papers.Where(p => p.Value.Text.Doable).OrderBy(p => p.Value.Rest.Length()).First().Key);
            await ToSignal(GetTree().CreateTimer(1.5), SceneTreeTimer.SignalName.Timeout);
        }

        if (gesture is "read" or "marked")
        {
            return;
        }

        Engine.TimeScale = 0.1;
        if (gesture == "take")
        {
            Hall.Board.TakePaper(Hall.Board.Papers.First(p => p.Value.Hovered).Key);
        }
        else if (gesture == "return")
        {
            QuestDefinition quest = _guild.Quests.First(q => QuestBoard.IsNear(_guild.Rank, q.MinRank) && !Board.Papers.Contains(q.Id));
            _fates.Mark(quest.Id, QuestFate.Bereaved, 7, 3, 2);
            Board.Remove(Board.Papers.OfType<string>().First());
            Hall.Board.Show(Board.Papers);
            Board.Pin(quest.Id);
            Hall.Board.PinnedByOther(Board.Papers.ToList().IndexOf(quest.Id), quest.Id, "Rentrés à deux.");
        }
        else
        {
            OtherTakesPaper();
        }
    }

    /// <summary>Le carnet (touche J) : les papiers qu'on a sur soi.</summary>
    private void OpenJournal() => OpenJournal(JournalPage.Quests);

    private void OpenJournal(JournalPage page)
    {
        StopWalking();
        _journalMenu.Open((Hall ?? _settlements.FirstOrDefault()?.Hall)?.Board.Press, ReadJournal, () => (ReadCompanies(), Today), ReadStories, FollowQuest, page);
    }

    private IReadOnlyList<JournalEntry> ReadJournal()
        => _guild.ActiveQuests
            .Select(q => (Quest: q, Paper: ReadPaper(q.Id)))
            .Where(e => e.Paper is not null)
            .Select(e => new JournalEntry(
                e.Quest.Id,
                e.Paper!,
                _guild.Progress(e.Quest, _inventory),
                _guild.CountOf(e.Quest),
                _guild.StatusOf(e.Quest, _inventory, PlaySeconds) == QuestStatus.Ready,
                _guild.CountOf(e.Quest) > e.Quest.Count ? e.Quest.Reveal : string.Empty))
            .Concat(RuinEntries())
            .Concat(FavourEntries())
            .Select(e => e with { Followed = _tracking.Follows(e.Id) })
            .ToList();

    /// <summary>Outil de développement : un carnet garni (une quête neuve, une ratée par d'autres, un mensonge éventé).</summary>
    private void DemoJournal(bool empty)
    {
        if (!empty)
        {
            string[] wanted = { "gather_stones", "hunt_goblins", "hunt_wolves" };
            foreach (string id in wanted)
            {
                _guild.Accept(id, _inventory, PlaySeconds);
            }

            _fates.Mark("hunt_wolves", QuestFate.Bereaved, 7, 3, 2);
            for (int i = 0; i < 4; i++)
            {
                _guild.RecordKill(_guild.Quests.First(q => q.Id == (i < 3 ? "hunt_goblins" : "hunt_wolves")).TargetId);
            }

            _guild.DiscoverLies(_inventory);
        }

        OpenJournal();
    }

    private PaperText? ReadPaper(string questId)
    {
        if (_guild.Quests.FirstOrDefault(q => q.Id == questId) is not { } quest)
        {
            return null;
        }

        QuestResource? source = QuestSource(questId);
        QuestMark? mark = _fates.MarkOf(questId);
        int gold = _fates.GoldFor(quest);
        // Un même papier s'use toujours pareil : la graine vient de son nom, pas du hasard.
        int seed = questId.Aggregate(17, (h, c) => ((h * 31) + c) % 99991);
        return new PaperText(
            quest.Id,
            quest.Title,
            quest.Description,
            TargetText(quest),
            $"{Coins.Text(gold)}, {quest.RewardXp} XP",
            source?.Author ?? "Elwen, pour la guilde",
            source?.Hand ?? 0,
            quest.MinRank,
            QuestBoard.IsNear(_guild.Rank, quest.MinRank))
        {
            Seed = seed + ((mark?.Times ?? 0) * 101),
            Note = mark is not null ? Hall?.Board.Notes.NoteFor(mark) ?? string.Empty : ClauseOf(quest) is { } clause ? ClauseNote(clause.Clause, seed) : string.Empty,
            OldReward = gold > quest.RewardGold ? Coins.Text(quest.RewardGold) : string.Empty,
            Urgent = quest.Urgent,
            Dirt = mark is null ? 0f : Mathf.Min(1f, 0.45f + (mark.Times * 0.2f)),
            Blood = mark?.Fate switch { QuestFate.Wounded => 0.55f, QuestFate.HeroFell => 0.7f, QuestFate.Bereaved or QuestFate.Lost => 1f, _ => 0f },
        };
    }
}
