using System.Linq;
using System.Threading.Tasks;
using Godot;
using Isekai.Data;
using Isekai.Presentation.Town;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Journal;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Town;

namespace Isekai.Presentation.World;

/// <summary>Contrôles du chapitre 1 : qui s'évanouit ne perd personne, qui meurt perd Hilda, et une épreuve se juge en vrai.</summary>
public partial class WorldController
{
    /// <summary>De quoi être admis dans cette branche.</summary>
    private void TrainBranch(string family)
    {
        CardResource card = _cardsById.Values.First(c => c.Family == family && !IsStance(c.Id));
        _progress.TryAddToCollection(card.Id);
        _progress.Apply(new CombatRewards(0, new System.Collections.Generic.Dictionary<string, CardReward> { [card.Id] = new CardReward(2000, 0) }));
    }

    private async Task ProbeChapter()
    {
        (Erasures alive, StoryLog told, Tutorial taught) = (_erasures, _stories, _tutorial);
        _erasures = new Erasures();
        _stories = new StoryLog();
        TaleResource chapter = Catalog.Stories.Single(s => s.IsChapter);
        Probe(!Stories.Contains(chapter) && ChapterText().Length == 0, "le chapitre commence avant la première mort");

        _tutorial = new Tutorial();
        Erase();
        Probe(IsFaint && !_erasures.HasBegun, "un évanouissement efface quelqu'un");
        _tutorial = taught;

        // Le rôdeur de Hilda : trois jours où l'on ne choisit rien et où personne ne disparaît, puis Elwen l'annonce.
        Watcher before = _watcher;
        _watcher = new Watcher();
        _watcher.Hire(PlaySeconds);
        int coins = _purse.Copper;
        _awaitingReturn = true;
        ChooseReturn(_heroCell);
        Probe(IsFaint && _deathScreen.IsOpen, "le rôdeur laisse le héros par terre");
        WakeUp(DeathReturn.Watched, _heroCell);
        _deathScreen.Close();
        Probe(_room == Infirmary && _purse.Copper == coins && !_erasures.HasBegun && !IsWatchOver, "le rôdeur ne ramène pas le héros à l'infirmerie, ou se fait payer");
        LeaveRoom();
        Probe(CaptureSave().World.WatchedUntil == _watcher.EndsAt, "la sauvegarde oublie le rôdeur");
        _watcher = new Watcher(PlaySeconds - 1);
        RefreshObjective();
        Probe(!IsFaint && IsWatchOver && FirstDayPlace()?.Name == WatchClerk && _firstDayMark is not null && _objective.Text.Contains(WatchClerk, System.StringComparison.Ordinal), $"rien ne dit que le rôdeur est parti ({IsFaint}, {IsWatchOver}, {FirstDayPlace()?.Name}, {_firstDayMark is not null}, {_objective.Text})");
        Probe(WatchTalk(WatchClerkId) is not null && WatchTalk(WatchClerkId) is null && _firstDayMark is null, "Elwen ne parle pas du rôdeur, ou en parle deux fois");
        _watcher = before;

        // L'épreuve, jouée dans la vraie Carrière avec une condition facile.
        _erasures = new Erasures(new[] { Erasures.First });
        StoryChoiceResource join = chapter.Steps.SelectMany(s => s.Choices).First(c => c.Branch?.Family == "sword");
        (BranchResource real, join.Branch) = (join.Branch!, (BranchResource)join.Branch!.Duplicate());
        join.Branch.Trials = new() { new ClauseResource { Id = "easy", Kind = ClauseKind.Swift, Amount = 99, Short = "en 99 tours" }, real.Trials[1], real.Trials[2] };
        join.Branch.Family = _loadout.EquippedFamilies.FirstOrDefault() ?? "sword";
        Replay(chapter, new[] { "where", "ask_books", "thank_guard", join.Id });
        Probe(Trial is { Step.Id: "trial_1" } && !IsTrialHere && TrialReminder().Text.Length == 0, "la première épreuve ne s'ouvre pas");
        DungeonSite quarry = SiteOf(QuarryId)!;
        StandOn(quarry.Cell);
        EnterDungeon(quarry);
        await Frames(2);
        Probe(IsTrialHere && TrialReminder().Text.Contains("99", System.StringComparison.Ordinal), "rien ne rappelle l'épreuve dans le donjon");
        Refreshed();
        _heroView.SnapTo(_den!.At(_den.Plan.Rooms[0].Center));
        _guards.ForEach(g => g.Man.Hp = 1);
        FightRoom(_guards.First(g => g.Room == _den.Plan.Rooms[0]).Man, surprise: true);
        await PlayFight(60);
        await Frames(2);
        Probe(_stories.Chose(chapter.Id, "passed_1") && Trial is { Step.Id: "trial_2" }, "un combat gagné dans les règles ne vaut pas l'épreuve");
        Probe(!ReadStories().First(e => e.Title == chapter.Title).Goal.Contains("99", System.StringComparison.Ordinal), "le carnet en reste à la première épreuve");
        join.Branch = real;

        // Qui n'est jamais mort le fait ici, et garde son sac.
        _erasures = new Erasures();
        _stories = new StoryLog();
        _denCleared = true;
        _hoard = 30;
        Probe(WillCollapse && !IsOtherHilda, "la Carrière tient debout");
        (int purse, Vector3 rack) = (_purse.Copper, _weaponRack!.GlobalPosition);
        ClimbOut();
        for (int i = 0; i < 900 && (_changingRoom || !_awaitingReturn); i++)
        {
            await Frames(1);
        }

        Probe(!InDen && _deathScreen.IsOpen && _purse.Copper > purse, "l'éboulement coûte son butin au héros");
        WakeUp(DeathReturn.Options(_purse.Copper, _progress.Level, 0, healerHelps: false)[0], _heroCell);
        _deathScreen.Close();
        Vector3 start = Grid.CellToWorld(HexCoord.Zero);
        Probe(IsOtherHilda && Mathf.Abs((rack.X - start.X) + (_weaponRack!.GlobalPosition.X - start.X)) < 0.05f && HildaFace.ResourcePath.Contains("other", System.StringComparison.Ordinal), "Hilda est toujours Hilda");
        Probe(Stories.Contains(chapter) && ChapterText().Length > 0 && StoryChoices(HildaId, InstructorName).Any() && StoriesOnMap().Any(p => p.Cell == HexCoord.Zero), "la nouvelle Hilda n'a rien à dire");
        Probe(CaptureSave().World.Erased.SequenceEqual(new[] { Erasures.First }), "l'effacée n'est pas dans la sauvegarde");
        Erase();
        string second = _erasures.Capture()[^1];
        Probe(second != Erasures.First && VillagerData(second) is { Other: not null, IsKin: false }, "la deuxième mort n'efface personne");
        HouseView library = _settlements.SelectMany(s => s.Houses).Single(h => h.OrderOnly.Length > 0);
        Probe(!IsInAnOrder && StoryAt(library, "Book") is null, "la bibliothèque s'ouvre à tout le monde");

        (_erasures, _stories) = (alive, told);
        ClearTrainingCentre();
        BuildTrainingCentre();
        LeaveRoom();
        Refreshed();
    }
}
