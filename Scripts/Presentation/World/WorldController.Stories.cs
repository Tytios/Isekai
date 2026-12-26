using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.UI;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Town;

namespace Isekai.Presentation.World;

/// <summary>
/// Histoires en plusieurs étapes (notes de conception §10.11) : on parle à quelqu'un, on va voir quelque part, on
/// choisit, et le pays s'en souvient. Les règles sont dans <see cref="StoryLog"/>, les textes dans <c>Data/Story/</c>.
/// </summary>
public partial class WorldController
{
    /// <summary>À quelle distance (dalles) la scène se pose et s'enlève : toujours hors de vue.</summary>
    private const int StorySceneRange = 14;

    private StoryLog _stories = new();
    private readonly Dictionary<StorySceneResource, HexCoord> _storyCells = new();
    private readonly Dictionary<StorySceneResource, Node3D> _storyViews = new();

    /// <summary>Les histoires appartiennent au monde : chez un ami, ce sont les siennes.</summary>
    private IEnumerable<TaleResource> Stories => IsGuest || !_tutorial.IsDone ? Enumerable.Empty<TaleResource>() : Catalog.Stories;

    private StoryStepResource? CurrentStep(TaleResource story)
        => _stories.StepOf(story.Plan, _guild.Rank) is { } step ? story.Steps.First(s => s.Id == step.Id) : null;

    /// <summary>Les endroits à montrer : l'étape en cours, et ce que les histoires finies ont laissé.</summary>
    private IEnumerable<(TaleResource Story, StorySceneResource Scene)> StoryScenes()
    {
        foreach (TaleResource story in Stories)
        {
            if (CurrentStep(story)?.Scene is { } scene)
            {
                yield return (story, scene);
            }

            foreach (StoryEchoResource echo in Echoes(story).Where(e => e.Scene is not null))
            {
                yield return (story, echo.Scene!);
            }
        }
    }

    private IEnumerable<StoryEchoResource> Echoes(TaleResource story)
        => _stories.IsOver(story.Id) ? story.Echoes.Where(e => _stories.Chose(story.Id, e.Choice)) : Enumerable.Empty<StoryEchoResource>();

    /// <summary>Où se tient la scène : toujours au même endroit pour un monde donné.</summary>
    private HexCoord StoryCell(TaleResource story, StorySceneResource scene)
    {
        if (_storyCells.TryGetValue(scene, out HexCoord known))
        {
            return known;
        }

        HexCoord village = _settlements.First(s => s.Data.Id == story.Village).Cell;
        Vector2 way = Vector2.Right.Rotated(Mathf.DegToRad(scene.Bearing));
        float step = (Grid.CellToWorld(HexCoord.Zero) - Grid.CellToWorld(HexCoord.Zero.Neighbors().First())).Length();
        HexCoord aim = Grid.WorldToCell(Grid.CellToWorld(village) + (new Vector3(way.X, 0f, way.Y) * scene.Distance * step));
        HexCoord cell = HexCoord.Range(aim, 8)
            .Where(c => _world.CellAt(c) is { IsWalkable: true } at && at.Feature != HexFeature.Trees && !InCampZone(c) && !_ruins.Contains(c) && !_storyCells.ContainsValue(c)
                && _dungeonSites.All(d => d.Cell.DistanceTo(c) > 1) && !OnAnyRoad(c) && c.Neighbors().Count(n => _world.CellAt(n).Feature == HexFeature.Trees) <= 2
                && Grid.FootingAt(Grid.CellToWorld(c), EncounterFootprint, 2f).IsSound)
            .OrderBy(c => c.DistanceTo(aim)).ThenBy(c => c.Q).ThenBy(c => c.R)
            .DefaultIfEmpty(aim)
            .First();
        _storyCells[scene] = cell;
        return cell;
    }

    private void TickStories()
    {
        if (_combat is not null || InDen)
        {
            return;
        }

        List<(TaleResource Story, StorySceneResource Scene)> wanted = StoryScenes().ToList();
        foreach ((StorySceneResource scene, Node3D view) in _storyViews.ToList())
        {
            HexCoord cell = _storyCells[scene];
            // On ne retire rien sous les yeux du joueur.
            if (cell.DistanceTo(_heroCell) > StorySceneRange || !_map.Contains(cell))
            {
                _obstacles.Remove(EncounterObstacle(view.GlobalPosition));
                view.QueueFree();
                _storyViews.Remove(scene);
                continue;
            }

            view.Visible = _fog.IsVisible(cell) || _fog.Explored.Contains(cell);
        }

        foreach ((TaleResource story, StorySceneResource scene) in wanted.Where(w => !_storyViews.ContainsKey(w.Scene)))
        {
            HexCoord cell = StoryCell(story, scene);
            if (cell.DistanceTo(_heroCell) <= StorySceneRange && _map.Contains(cell) && scene.Stage is { } stage && !_storyViews.Keys.Any(s => _storyCells[s] == cell))
            {
                _storyViews[scene] = BuildScene(stage, cell);
                Log.Info(LogCategory, $"Histoire {story.Id} : la scène est posée en {cell}.");
            }
        }
    }

    private Offer? StoryOffer(Vector3 hero)
    {
        foreach ((TaleResource story, StorySceneResource scene) in StoryScenes())
        {
            if (scene.Stage is { } stage && _storyViews.TryGetValue(scene, out Node3D? view) && view.Visible && Flat2(view.GlobalPosition - hero).Length() <= EncounterReach)
            {
                return new Offer(stage.Prompt, () => VisitStory(story, scene, view), ContourKind.Use, view);
            }
        }

        return null;
    }

    private void VisitStory(TaleResource story, StorySceneResource scene, Node3D view)
    {
        StopWalking();
        FaceScene(view);
        if (CurrentStep(story) is { } step && step.Scene == scene)
        {
            OpenStep(story, step, scene.Stage!.Title);
        }
        else
        {
            _choiceMenu.Open(scene.Stage!.Title, scene.Stage.Text, () => new List<MenuChoice>(), aside: true);
        }
    }

    /// <summary>Ce dont on peut parler avec cet habitant.</summary>
    private IEnumerable<MenuChoice> StoryChoices(Villager villager)
        => Stories
            .Select(s => (Story: s, Step: CurrentStep(s)))
            .Where(s => s.Step is not null && s.Step.Villager == villager.Data.Id)
            .Select(s => new MenuChoice(s.Step!.Topic, () =>
            {
                OpenStep(s.Story, s.Step, villager.Data.Name);
                return null;
            }));

    private void OpenStep(TaleResource story, StoryStepResource step, string title)
    {
        bool done = false;
        int left = _stories.PreyLeft(story.Plan, _guild.Rank);
        _choiceMenu.Open(title, left > 0 ? $"{step.Waiting}\n({step.Prey!.Plural} : encore {left})" : step.Text, () => done
            ? new List<MenuChoice>()
            : _stories.Options(story.Plan, _guild.Rank).Select(o => step.Choices.First(c => c.Id == o.Id)).Select(c => new MenuChoice(c.Label, () =>
            {
                string? answer = Decide(story, c);
                done = answer is not null;
                return answer;
            }, CanDecide(c), c.Hint)).ToList(), "banner_village", aside: step.Scene is not null);
    }

    private bool CanDecide(StoryChoiceResource choice)
        => (choice.Gives is not { } gift || _inventory.Count(gift.Id) >= choice.GivesCount) && (choice.Copper >= 0 || _purse.Copper >= -choice.Copper) && _stamina.Current > choice.Effort - 1;

    /// <summary>Le héros a choisi : on paie, on reçoit, et l'histoire avance.</summary>
    private string? Decide(TaleResource story, StoryChoiceResource choice)
    {
        if (!CanDecide(choice) || !_stories.Choose(story.Plan, _guild.Rank, choice.Id))
        {
            return null;
        }

        var gains = new List<string>();
        if (choice.Gives is { } gift)
        {
            _inventory.TryRemove(gift.Id, choice.GivesCount);
            gains.Add($"−{choice.GivesCount} {gift.Name.ToLowerInvariant()}");
        }

        if (choice.Gets is { } item)
        {
            _inventory.Add(item.Id, choice.GetsCount);
            gains.Add($"+{choice.GetsCount} {item.Name.ToLowerInvariant()}");
        }

        if (choice.Copper < 0)
        {
            _purse.TrySpend(-choice.Copper);
            gains.Add($"−{Coins.Text(-choice.Copper)}");
        }
        else if (choice.Copper > 0)
        {
            _purse.Earn(choice.Copper);
            Game.Instance.Audio.Play(Sfx.Coins);
            gains.Add($"+{Coins.Text(choice.Copper)}");
        }

        if (choice.Effort > 0)
        {
            _stamina.Spend(choice.Effort);
            gains.Add($"−{choice.Effort} endurance");
        }

        if (choice.Xp > 0)
        {
            ProgressReport report = _progress.Apply(new CombatRewards(choice.Xp, new Dictionary<string, CardReward>()));
            _heroHp = System.Math.Min(MaxHeroHp, _heroHp + report.HpGained);
            gains.Add($"+{choice.Xp} XP");
        }

        if (choice.Standing != 0 && _settlements.FirstOrDefault(s => s.Data.Id == story.Village) is { } village)
        {
            village.Standing = Standing.Shift(village.Standing, choice.Standing);
            gains.Add(choice.Standing > 0 ? $"on t'apprécie davantage : {village.Data.Name}" : $"on t'apprécie moins : {village.Data.Name}");
        }

        Log.Info(LogCategory, $"Histoire {story.Id} : {choice.Id}.");
        RefreshExplorationHud();
        SaveNow();
        string next = CurrentStep(story) is { } step ? $"\n\n{step.Goal}. (Noté dans ton carnet : {InputActions.KeyOf(InputActions.Journal)}.)" : string.Empty;
        return $"{choice.Reply}{(gains.Count > 0 ? $"\n({string.Join(", ", gains)})" : string.Empty)}{next}";
    }

    /// <summary>Un habitant parle d'une histoire : celle qui attend le héros, ou ce que la sienne a changé.</summary>
    private string? StoryTalk(Villager villager)
    {
        SeededRandom dice = Draw.For(Seed, "story-" + villager.Data.Id, Today);
        string? echo = Stories.SelectMany(Echoes).Where(e => e.Villager == villager.Data.Id && e.Lines.Length > 0).Select(e => e.Lines[dice.Next(0, e.Lines.Length)]).FirstOrDefault();
        if (echo is not null)
        {
            return dice.Next(0, 3) > 0 ? echo : null;
        }

        return Stories
            .Where(s => !_stories.IsStarted(s.Id) && s.Whispers.Length > 0 && s.Village == _here?.Data.Id && CurrentStep(s) is { } step && step.Villager != villager.Data.Id)
            .Select(s => dice.Next(0, 4) == 0 ? s.Whispers[villager.Index % s.Whispers.Length] : null)
            .FirstOrDefault(w => w is not null);
    }

    private bool HasPerk(StoryPerk perk)
        => Stories.Any(s => s.Steps.SelectMany(step => step.Choices).Any(c => c.Perk == perk && _stories.Chose(s.Id, c.Id)));

    /// <summary>La page « Histoires » du carnet.</summary>
    private IReadOnlyList<StoryEntry> ReadStories()
        => Stories.Where(s => _stories.IsStarted(s.Id)).Select(s =>
        {
            List<string> notes = _stories.PathOf(s.Id).Select(id => s.Steps.SelectMany(step => step.Choices).FirstOrDefault(c => c.Id == id)?.Note ?? string.Empty).Where(n => n.Length > 0).ToList();
            StoryStepResource? step = CurrentStep(s);
            int left = _stories.PreyLeft(s.Plan, _guild.Rank);
            string where = step?.Scene is { } scene ? $" ({WayTo(StoryCell(s, scene))})" : string.Empty;
            return new StoryEntry(s.Title, notes, step is null ? string.Empty : step.Goal + where + (left > 0 ? $" · {step.Prey!.Plural} : encore {left}" : string.Empty));
        }).ToList();

    /// <summary>Les endroits où une histoire commencée attend le héros.</summary>
    private IEnumerable<(HexCoord Cell, string Name)> StoriesOnMap()
        => Stories.Where(s => _stories.IsStarted(s.Id)).Select(s => (Story: s, CurrentStep(s)?.Scene)).Where(s => s.Scene is not null).Select(s => (StoryCell(s.Story, s.Scene!), s.Story.Title));
}
