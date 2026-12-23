using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Isekai.Core;
using Isekai.Data;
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
        hall.Board.Closed += () =>
        {
            _heroView.Visible = true;
            Hud.Visible = true;
            RefreshObjective();
        };
        hall.Crowd.SetUp(hall, Parties.SelectMany(p => p.Members).Select(m => m.Visual).OfType<UnitVisualResource>().Distinct().ToList());
        hall.Crowd.Others = () => _villagers.Where(v => v.View.Speed > 0.2f && GuildHallView.Holds(v.View.GlobalPosition)).Select(v => v.View.GlobalPosition).Append(_heroView.GlobalPosition);
        hall.Crowd.PaperTaken += OtherTakesPaper;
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
        if (_board.Refresh(_guild, _inventory, day, PlaySeconds, new Simulation.Common.SeededRandom((Seed * 31) + day)))
        {
            Log.Info(LogCategory, $"Tableau de quêtes regarni (jour {day}) : {string.Join(", ", _board.Papers.OfType<string>())}.");
        }

        _hall?.Board.Show(_board.Papers);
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

    /// <summary>Un autre aventurier se sert, devant nous ou pendant qu'on regarde ailleurs.</summary>
    private void OtherTakesPaper()
    {
        _otherHandAt = _time + OtherHandDelay;
        if (_board.TakenByOther(_guild, _boardRandom) is { } taken)
        {
            Log.Info(LogCategory, $"Un autre aventurier a pris « {taken.Quest.Title} ».");
            _hall?.Board.TakenByOther(taken.Slot);
        }
    }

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

        await ToSignal(GetTree().CreateTimer(2.5), SceneTreeTimer.SignalName.Timeout);
        if (gesture != "other")
        {
            _hall.Board.Choose(Vector2I.Right);
            await ToSignal(GetTree().CreateTimer(1.5), SceneTreeTimer.SignalName.Timeout);
        }

        if (gesture == "read")
        {
            return;
        }

        Engine.TimeScale = 0.1;
        if (gesture == "take")
        {
            _hall.Board.TakePaper(_hall.Board.Papers.First(p => p.Value.Hovered).Key);
        }
        else
        {
            OtherTakesPaper();
        }
    }

    private PaperText? ReadPaper(string questId)
    {
        if (_guild.Quests.FirstOrDefault(q => q.Id == questId) is not { } quest)
        {
            return null;
        }

        QuestResource? source = Village?.Quests.FirstOrDefault(q => q.Id == questId);
        string target = quest.Kind == QuestKind.Hunt ? Bestiary.FirstOrDefault(m => m.Id == quest.TargetId)?.Name ?? quest.TargetId : ItemName(quest.TargetId);
        return new PaperText(
            quest.Id,
            quest.Title,
            quest.Description,
            $"{quest.Count} × {target}",
            $"{quest.RewardGold} couronnes, {quest.RewardXp} XP",
            source?.Author ?? "Elwen, pour la guilde",
            source?.Hand ?? 0,
            quest.MinRank,
            QuestBoard.IsNear(_guild.Rank, quest.MinRank));
    }
}
