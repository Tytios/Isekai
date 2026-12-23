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
/// Le hall de la guilde, vu du monde (notes de conception §10.5) : entrer, sortir, le tableau de quêtes
/// et ce que les autres aventuriers y prennent.
/// </summary>
/// <remarks>
/// Pendant la visite, le héros est toujours « dans le hameau » pour les règles : le monde reste figé.
/// Seule la salle vit, avec l'heure et les habitants.
/// </remarks>
public partial class WorldController
{
    private const float HallZoom = 8.5f;

    /// <summary>Le héros hésite : passé ce délai devant le tableau, quelqu'un d'autre se sert.</summary>
    private const double OtherHandDelay = 30.0;

    private readonly Simulation.Common.SeededRandom _boardRandom = new(System.Environment.TickCount);
    private GuildHallView? _hall;
    private QuestBoard _board = new();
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

    /// <summary>Le héros est dans le hall de la guilde.</summary>
    private bool InHall { get; set; }

    private void PlaceGuildHall()
    {
        var layer = new CanvasLayer { Name = "Curtain", Layer = 20 };
        AddChild(layer);
        _curtain = new ColorRect { Color = new Color(0.01f, 0.01f, 0.02f, 0f), MouseFilter = Control.MouseFilterEnum.Ignore };
        layer.AddChild(_curtain);
        _curtain.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

        if (_hamlet is null || GuildHallScene?.Instantiate() is not GuildHallView hall)
        {
            Log.Error(LogCategory, "Scène du hall de la guilde manquante.");
            return;
        }

        hall.Name = "GuildHall";
        hall.Position = _hamlet.Position with { Y = GuildHallView.Depth };
        // Pas sous la grille : elle est cachée pendant la visite.
        AddChild(hall);
        _hall = hall;
        hall.Walker.IsPaused = () => MenuOpen || _changingRoom;
        hall.Walker.People = () => PeopleIn(hall: true);
        hall.Walker.PersonModel = VillagerModel;
        hall.Walker.IsOpen = CounterIsUnattended;
        hall.Walker.Interacted += OnHamletInteraction;
        hall.Board.Read = ReadPaper;
        hall.Board.Take = TakeQuest;
        hall.Board.Wear = () => HeroHands;
        hall.Board.Closed += () =>
        {
            _heroView.Visible = true;
            Hud.Visible = true;
            RefreshObjective();
        };
        hall.Crowd.SetUp(hall, Parties.SelectMany(p => p.Members).Concat(Catalog.Companions).Select(m => m.Visual).OfType<UnitVisualResource>().Distinct().ToList());
        hall.Crowd.Others = () => _villagers.Where(v => v.View.Speed > 0.2f && GuildHallView.Holds(v.View.GlobalPosition)).Select(v => v.View.GlobalPosition).Append(_heroView.GlobalPosition);
        hall.Crowd.PaperTaken += size => OtherTakesPaper(size);
    }

    /// <summary>On parle à la personne derrière son comptoir ; si elle est sortie, on se sert du registre ou de la cloche.</summary>
    private bool CounterIsUnattended(TownInteraction interaction)
        => interaction.Kind != TownInteractionKind.OpenMenu
            || !_villagers.Any(v => v.Data.ServiceTab.ToString(System.Globalization.CultureInfo.InvariantCulture) == interaction.Id && v.View.Speed < 0.2f && GuildHallView.Holds(v.View.GlobalPosition));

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

    private void EnterHall()
    {
        if (_hall is null || _hamlet is null || InHall)
        {
            return;
        }

        if (!InHamlet)
        {
            _welcomed = true;
            EnterHamlet();
        }

        ulong started = Time.GetTicksMsec();
        _hamlet.Walker.Leave();
        InHall = true;
        Grid.Visible = false;
        _campfire.Visible = false;
        Sun.Visible = false;
        RefreshBoard();
        _hall.Enter(_heroView, CameraRig, Camera, HallTime, WorldHour);
        foreach ((Expedition trip, double at) in _backLately.Where(b => _time - b.At < 240))
        {
            _hall.Crowd.Return(trip.Size, trip.Survivors, HallTime, alreadySeated: true);
        }

        _backLately.Clear();
        CameraRig.FollowTarget = _heroView;
        CameraRig.Confine = _hall.Confine;
        CameraRig.ZoomTo(HallZoom);
        _atmosphere.Indoors = true;
        RefreshObjective();
        Log.Info(LogCategory, $"Entrée dans le hall de la guilde : {_hall.Crowd.Count} aventuriers attablés, {_hall.Board.Papers.Count} papiers au tableau ({Time.GetTicksMsec() - started} ms).");
    }

    private void LeaveHall()
    {
        if (_hall is null || _hamlet is null || !InHall)
        {
            return;
        }

        _hall.Leave(Camera);
        InHall = false;
        CameraRig.Confine = null;
        _atmosphere.Indoors = false;
        Grid.Visible = true;
        _campfire.Visible = true;
        Sun.Visible = true;
        _heroView.SnapTo(_hamlet.PlacePosition("hall_door", 0));
        _heroView.FaceNow(_hamlet.PlacePosition("square", 0));
        CameraRig.RestoreYaw(_hamlet.Rotation.Y + Mathf.Pi);
        CameraRig.SnapTo(_heroView.GlobalPosition);
        CameraRig.ZoomTo(HamletZoom);
        _hamlet.Walker.Enter(_heroView, CameraRig, Camera);
        RefreshObjective();
        SaveNow();
        Log.Info(LogCategory, "Sortie du hall de la guilde.");
    }

    /// <summary>De n'importe où, le héros se retrouve dans le hall (fin de la formation, réveil).</summary>
    private void ArriveInHall()
    {
        if (_hall is null || _hamlet is null)
        {
            return;
        }

        StopWalking();
        _heroCell = _village;
        RefreshChunks();
        _heroView.SnapTo(_hamlet.PlacePosition("hall_door", 0));
        RefreshFog(force: true);
        EnterHall();
        RefreshExplorationHud();
        SaveNow();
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

    private void TickHall()
    {
        if (_hall is null)
        {
            return;
        }

        _hall.Walker.SetWalkSpeed(Mathf.Min(HeroSpeed, WalkSpeed));
        _hall.SetHour(WorldHour, _atmosphere.Darkness);
        _hall.Crowd.Tick(HallTime, WorldHour);
        if (_board.Day != DayClock.Day(PlaySeconds) && !_hall.Board.IsBusy)
        {
            RefreshBoard();
        }

        if (_hall.Board.IsOpen && _time >= _otherHandAt && !_hall.Board.IsBusy)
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
        if (_board.Refresh(_guild, _inventory, day, PlaySeconds, new Simulation.Common.SeededRandom((Seed * 31) + day), _fates))
        {
            _hall?.Board.Sweep();
            Log.Info(LogCategory, $"Tableau de quêtes regarni (jour {day}) : {string.Join(", ", _board.Papers.OfType<string>())}.");
        }

        _hall?.Board.Show(_board.Papers);
        if (_hall is not null)
        {
            _hall.Groups.Show(ReadRequests().Select(r => r.Paper).ToList(), _hall.Board.Press);
        }
    }

    private void OpenBoard()
    {
        if (_hall is null || _hall.Board.IsOpen)
        {
            return;
        }

        RefreshBoard();
        _heroView.PlayIdle();
        _heroView.Visible = false;
        // Rien que le tableau et sa main.
        Hud.Visible = false;
        _otherHandAt = _time + OtherHandDelay;
        _hall.Board.Open(Camera);
        RefreshObjective();
    }

    /// <summary>Un autre aventurier se sert, devant nous ou pendant qu'on regarde ailleurs ; son groupe part pour de bon.</summary>
    private void OtherTakesPaper(int size = 0)
    {
        _otherHandAt = _time + OtherHandDelay;
        if (_board.TakenByOther(_guild, _boardRandom) is { } taken)
        {
            Expedition trip = _fates.Depart(taken.Quest, size > 0 ? size : _boardRandom.Next(2, 5), PlaySeconds, _boardRandom);
            Log.Info(LogCategory, $"Un autre groupe a pris « {taken.Quest.Title} » ({trip.Size} aventuriers, retour dans {trip.ReturnsAt - PlaySeconds:0} s).");
            _hall?.Board.TakenByOther(taken.Slot, GroupName(trip.Seed));
        }
    }

    private string GroupName(int seed) => _hall?.Board.Notes.GroupName(seed) ?? "Un groupe";

    /// <summary>
    /// Les groupes partis finissent par rentrer… ou pas (§10.6). Un échec ramène le papier au tableau,
    /// taché et annoté.
    /// </summary>
    private void TickExpeditions()
    {
        // Pendant un geste au tableau, on attend : deux bras au même endroit se gêneraient.
        if (_hall is null || _hall.Board.IsBusy || _fates.Away.Count == 0)
        {
            return;
        }

        foreach (Expedition trip in _fates.Tick(PlaySeconds).Where(e => !e.Succeeds))
        {
            Log.Info(LogCategory, $"« {trip.QuestId} » ratée par {GroupName(trip.Seed)} : {trip.Survivors} sur {trip.Size} sont revenus.");
            int? slot = _board.Pin(trip.QuestId) ? _board.Papers.ToList().IndexOf(trip.QuestId) : null;
            if (!InHall)
            {
                _backLately.Add((trip, _time));
                continue;
            }

            _hall.Crowd.Return(trip.Size, trip.Survivors, HallTime, alreadySeated: false);
            if (slot is { } place)
            {
                _hall.Board.PinnedByOther(place, trip.QuestId, trip.Survivors == 0
                    ? $"{GroupName(trip.Seed)} ne sont pas revenus. Elwen remet leur papier au tableau."
                    : $"{GroupName(trip.Seed)} sont rentrés. Leur quête, non.");
            }
        }
    }

    /// <summary>Le héros tombe : la quête qui l'a mené là est perdue, et son papier en garde la trace.</summary>
    private void FailQuest(Simulation.Combat.CombatSession session, Simulation.Combat.Combatant hero)
    {
        HashSet<string> foes = session.Combatants.Where(c => c.Team == Simulation.Combat.Team.Monsters && c.Team != hero.Team).Select(c => c.DefinitionId).ToHashSet();
        if (_guild.ActiveQuests.FirstOrDefault(q => q.Kind == QuestKind.Hunt && foes.Contains(q.TargetId)) is not { } quest)
        {
            return;
        }

        _guild.Abandon(quest.Id);
        _fates.Mark(quest.Id, QuestFate.HeroFell, _boardRandom.Next(0, 100000));
        _board.Pin(quest.Id);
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

        if (!_board.Tear(questId, _guild, _inventory, PlaySeconds))
        {
            return !QuestBoard.IsNear(_guild.Rank, quest.MinRank)
                ? $"Rang {quest.MinRank} : la guilde ne te la confiera pas."
                : $"Tu mènes déjà {_guild.MaxActive} quêtes. Rends-en une au comptoir, ou renonces-y.";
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
        if (gesture is null || _hall is null)
        {
            return;
        }

        if (gesture == "marked")
        {
            // Des papiers déjà ratés, un de chaque sorte.
            int fate = 0;
            foreach (BoardPaper paper in _hall.Board.Papers.Values.Where(p => p.Text.Doable).OrderBy(p => p.Rest.Length()).Take(5))
            {
                _fates.Mark(paper.Text.Id, (QuestFate)(fate++ % 5), 11 + (fate * 23), 3, 2);
            }

            _hall.Board.Show(_board.Papers);
        }

        await ToSignal(GetTree().CreateTimer(2.5), SceneTreeTimer.SignalName.Timeout);
        if (gesture != "other")
        {
            // Le papier accessible le plus proche du milieu.
            _hall.Board.Choose(_hall.Board.Papers.Where(p => p.Value.Text.Doable).OrderBy(p => p.Value.Rest.Length()).First().Key);
            await ToSignal(GetTree().CreateTimer(1.5), SceneTreeTimer.SignalName.Timeout);
        }

        if (gesture is "read" or "marked")
        {
            return;
        }

        Engine.TimeScale = 0.1;
        if (gesture == "take")
        {
            _hall.Board.TakePaper(_hall.Board.Papers.First(p => p.Value.Hovered).Key);
        }
        else if (gesture == "return")
        {
            QuestDefinition quest = _guild.Quests.First(q => QuestBoard.IsNear(_guild.Rank, q.MinRank) && !_board.Papers.Contains(q.Id));
            _fates.Mark(quest.Id, QuestFate.Bereaved, 7, 3, 2);
            _board.Remove(_board.Papers.OfType<string>().First());
            _hall.Board.Show(_board.Papers);
            _board.Pin(quest.Id);
            _hall.Board.PinnedByOther(_board.Papers.ToList().IndexOf(quest.Id), quest.Id, "Rentrés à deux.");
        }
        else
        {
            OtherTakesPaper();
        }
    }

    /// <summary>Le carnet (touche J) : les papiers qu'on a sur soi.</summary>
    private void OpenJournal()
    {
        StopWalking();
        _journalMenu.Open(_hall?.Board.Press, ReadJournal, questId =>
        {
            ((IVillageHost)this).AbandonQuest(questId);
            return true;
        });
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

        QuestResource? source = Village?.Quests.FirstOrDefault(q => q.Id == questId);
        string target = quest.Kind == QuestKind.Hunt ? Species.FirstOrDefault(m => m.Id == quest.TargetId)?.Name ?? quest.TargetId : ItemName(quest.TargetId);
        QuestMark? mark = _fates.MarkOf(questId);
        int gold = _fates.GoldFor(quest);
        // Un même papier s'use toujours pareil : la graine vient de son nom, pas du hasard.
        int seed = questId.Aggregate(17, (h, c) => ((h * 31) + c) % 99991);
        return new PaperText(
            quest.Id,
            quest.Title,
            quest.Description,
            $"{quest.Count} × {target}",
            $"{Coins.Text(gold)}, {quest.RewardXp} XP",
            source?.Author ?? "Elwen, pour la guilde",
            source?.Hand ?? 0,
            quest.MinRank,
            QuestBoard.IsNear(_guild.Rank, quest.MinRank))
        {
            Seed = seed + ((mark?.Times ?? 0) * 101),
            Note = mark is null ? string.Empty : _hall?.Board.Notes.NoteFor(mark) ?? string.Empty,
            OldReward = gold > quest.RewardGold ? Coins.Text(quest.RewardGold) : string.Empty,
            Urgent = quest.Urgent,
            Dirt = mark is null ? 0f : Mathf.Min(1f, 0.45f + (mark.Times * 0.2f)),
            Blood = mark?.Fate switch { QuestFate.Wounded => 0.55f, QuestFate.HeroFell => 0.7f, QuestFate.Bereaved or QuestFate.Lost => 1f, _ => 0f },
        };
    }
}
