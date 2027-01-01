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
using Isekai.Simulation.Journal;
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
    private IEnumerable<TaleResource> Stories => IsGuest || !_tutorial.IsDone ? Enumerable.Empty<TaleResource>() : Catalog.Stories.Where(s => !s.AfterLoss || _erasures.HasBegun);

    /// <summary>L'étape où en est l'histoire, si le héros peut la continuer : une enquête payée attend qu'on en ait le contrat.</summary>
    private StoryStepResource? CurrentStep(TaleResource story) => !story.IsPosted || HoldsContract(story) ? NextStep(story) : null;

    private bool HoldsContract(TaleResource story) => _guild.ActiveQuests.Any(q => q.Kind == QuestKind.Inquiry && q.TargetId == story.Id);

    private StoryStepResource? NextStep(TaleResource story)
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

            foreach (StoryLeadResource lead in Leads(story).Where(l => l.Scene is not null))
            {
                yield return (story, lead.Scene!);
            }

            foreach (StoryEchoResource echo in Echoes(story).Where(e => e.Scene is not null))
            {
                yield return (story, echo.Scene!);
            }
        }
    }

    /// <summary>Les pistes connues de l'enquête en cours, suivies ou non.</summary>
    private List<StoryLeadResource> Leads(TaleResource story)
        => CurrentStep(story) is { Leads.Count: > 0 } step ? _stories.Leads(story.Plan, _guild.Rank).Select(l => step.Leads.First(d => d.Id == l.Id)).ToList() : new List<StoryLeadResource>();

    private bool IsFollowed(TaleResource story, StoryLeadResource lead) => _stories.SeenIn(story.Id).Contains(lead.Id);

    /// <summary>Le donjon de l'étape est vidé : ce qu'on en a rapporté peut se lire.</summary>
    private bool IsUnlocked(StoryStepResource step)
        => step.Dungeon.Length == 0 || (SiteOf(step.Dungeon) is { } site && (step.Floor > 0 ? RecordOf(site).Deepest >= step.Floor : _trophies.Has(step.Dungeon)));

    /// <summary>Où l'étape attend le héros : une scène, un donjon, la piste la plus proche, ou le village de celui qui l'attend.</summary>
    private HexCoord? PlaceOf(TaleResource story)
    {
        if (CurrentStep(story) is not { } step)
        {
            return null;
        }

        if (step.Scene is { } scene)
        {
            return StoryCell(story, scene);
        }

        if (step.Dungeon.Length > 0)
        {
            return SiteOf(step.Dungeon)?.Cell;
        }

        if (step.Villager == HildaId)
        {
            return HexCoord.Zero;
        }

        HexCoord village = _settlements.First(s => s.Data.Id == (step.Village.Length > 0 ? step.Village : story.Village)).Cell;
        return Leads(story).Where(l => !IsFollowed(story, l)).Select(l => l.Scene is { } spot ? StoryCell(story, spot) : village)
            .OrderBy(c => c.DistanceTo(_heroCell)).Cast<HexCoord?>().FirstOrDefault() ?? village;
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

        foreach (TaleResource story in Stories)
        {
            if (CurrentStep(story) is { Dungeon.Length: > 0, IsTrial: false } step && IsUnlocked(step) && SiteOf(step.Dungeon) is { } site && IsInstanceValid(site.View)
                && Flat2(site.View!.GlobalPosition - hero).Length() <= GateReach)
            {
                return new Offer(step.Prompt, () => OpenStep(story, step, site.Data.Name), ContourKind.Use, site.View!);
            }
        }

        return null;
    }

    private void VisitStory(TaleResource story, StorySceneResource scene, Node3D view)
    {
        StopWalking();
        FaceScene(view);
        if (Leads(story).FirstOrDefault(l => l.Scene == scene) is { } lead)
        {
            _choiceMenu.Open(scene.Stage!.Title, FollowLead(story, lead), () => new List<MenuChoice>(), aside: true);
            return;
        }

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
    private IEnumerable<MenuChoice> StoryChoices(string id, string name)
        => Stories
            .SelectMany(s => Leads(s).Where(l => l.Villager == id).Select(l => new MenuChoice(l.Topic, () => FollowLead(s, l)) { Glyph = "paper" }))
            .Concat(Stories
            .Select(s => (Story: s, Step: CurrentStep(s)))
            .Where(s => s.Step is not null && (s.Step.Villager == id || s.Step.Choices.Any(c => c.With == id)))
            .Select(s => new MenuChoice(s.Step!.Topic, () =>
            {
                OpenStep(s.Story, s.Step, name, id);
                return null;
            })));

    /// <summary>Le héros suit une piste : ce qu'il en apprend va dans le carnet, et peut en ouvrir d'autres.</summary>
    private string FollowLead(TaleResource story, StoryLeadResource lead)
    {
        int known = Leads(story).Count;
        if (!_stories.Follow(story.Plan, _guild.Rank, lead.Id))
        {
            return lead.Text;
        }

        Log.Info(LogCategory, $"Enquête {story.Id} : {lead.Id}.");
        Game.Instance.Audio.Play(Sfx.PaperTouch);
        SaveNow();
        RefreshExplorationHud();
        return Leads(story).Skip(known).FirstOrDefault() is { } more ? $"{lead.Text}\n\nNouvelle piste : {GameTranslation.Say(more.Goal)}." : lead.Text;
    }

    private void OpenStep(TaleResource story, StoryStepResource step, string title, string with = "")
    {
        IEnumerable<StoryChoiceResource> Choices() => _stories.Options(story.Plan, _guild.Rank).Select(o => step.Choices.First(c => c.Id == o.Id)).Where(c => c.With.Length == 0 || c.With == with);
        string said = Choices().FirstOrDefault(c => c.Pitch.Length > 0)?.Pitch ?? step.Text;
        bool done = false;
        int left = _stories.PreyLeft(story.Plan, _guild.Rank);
        int leads = _stories.LeadsShort(story.Plan, _guild.Rank);
        _choiceMenu.Open(title, leads > 0 ? $"{step.Waiting}\n(Pistes à suivre : encore {leads})" : left > 0 ? $"{step.Waiting}\n({step.Prey!.Plural} : encore {left})" : said, () => done
            ? new List<MenuChoice>()
            : Choices().Select(c => new MenuChoice(c.Label, () =>
            {
                string? answer = Decide(story, c);
                done = answer is not null;
                return answer;
            }, CanDecide(c), c.Hint) { Needs = NeedsOf(c) }).ToList(), "banner_village", aside: step.Scene is not null);
    }

    /// <summary>Un ordre ne prend que ceux qui savent déjà tenir l'arme.</summary>
    private bool KnowsBranch(BranchResource branch) => WeaponExpertise.Of(branch.Family, _progress, FamilyOf).Rank >= ExpertiseRank.Initiate;

    private MenuNeed[] NeedsOf(StoryChoiceResource choice)
        => choice.Branch is { } branch ? new[] { new MenuNeed(null, $"Carte de niveau {WeaponExpertise.ExperiencedLevel}", $"{WeaponExpertise.Of(branch.Family, _progress, FamilyOf).ExperiencedCards} / 1", KnowsBranch(branch)) } : System.Array.Empty<MenuNeed>();

    private bool CanDecide(StoryChoiceResource choice)
        => (choice.Branch is not { } branch || KnowsBranch(branch)) && (choice.Gives is not { } gift || _inventory.Count(gift.Id) >= choice.GivesCount) && (choice.Copper >= 0 || _purse.Copper >= -choice.Copper) && _stamina.Current > choice.Effort - 1;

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

        if (choice.GetsWeapon is { } arm && !_loadout.Owned.Contains(arm.Id))
        {
            GainWeapon(arm);
            gains.Add($"+{arm.Name}");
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
        Note(NoteKind.Step, $"Histoire {story.Id} : {choice.Id}");
        if (_stories.IsOver(story.Id))
        {
            Credit(QuestKind.Inquiry, story.Id, 1, withFriend: false);
            _ending = story.Ending is null ? _ending : story;
        }

        RefreshObjective();
        RefreshExplorationHud();
        SaveNow();
        string next = story.IsPosted && _stories.IsOver(story.Id) ? "\n\nAffaire classée. La guilde attend ton rapport." : CurrentStep(story) is { } step ? $"\n\n{GoalOf(step)}. (Noté dans ton carnet : {InputActions.KeyOf(InputActions.Journal)}.)" : string.Empty;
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
            List<string> notes = _stories.PathOf(s.Id).Select(id => s.Steps.SelectMany(step => step.Choices).FirstOrDefault(c => c.Id == id)?.Note ?? string.Empty)
                .Concat(_stories.SeenIn(s.Id).Select(id => s.Steps.SelectMany(step => step.Leads).FirstOrDefault(l => l.Id == id)?.Note ?? string.Empty)).Where(n => n.Length > 0).ToList();
            StoryStepResource? step = CurrentStep(s);
            int left = _stories.PreyLeft(s.Plan, _guild.Rank);
            string where = step is { Villager.Length: 0 } && PlaceOf(s) is { } place ? $" ({WayTo(place)})" : string.Empty;
            string goal = step is not null ? (step.Dungeon.Length > 0 && !step.IsTrial && IsUnlocked(step) ? $"{GameTranslation.Say(step.Prompt)}, à l'entrée" : GameTranslation.Say(GoalOf(step))) + where + (left > 0 ? $" · {step.Prey!.Plural} : encore {left}" : string.Empty)
                : NextStep(s) is not null ? "Reprendre le contrat au tableau de la guilde" : string.Empty;
            return new StoryEntry(s.Title, notes, goal)
            {
                Leads = Leads(s).Where(l => !IsFollowed(s, l)).Select(l => GameTranslation.Say(l.Goal) + (l.Scene is { } spot ? $" ({WayTo(StoryCell(s, spot))})" : string.Empty)).ToList(),
            };
        }).ToList();

    /// <summary>Les endroits où une histoire commencée attend le héros.</summary>
    private IEnumerable<(HexCoord Cell, string Name)> StoriesOnMap()
        => Stories.Where(s => (s.AfterLoss || _stories.IsStarted(s.Id)) && CurrentStep(s) is not null)
            .SelectMany(s => CurrentStep(s)!.Leads.Count == 0
                ? new[] { (Cell: PlaceOf(s), s.Title) }
                : Leads(s).Where(l => l.Scene is not null && !IsFollowed(s, l)).Select(l => (Cell: (HexCoord?)StoryCell(s, l.Scene!), s.Title)).ToArray())
            .Where(p => p.Cell is not null).Select(p => (p.Cell!.Value, p.Title));

    // ───────────────────────────── Le chapitre ─────────────────────────────

    /// <summary>L'histoire qui vient de se refermer, et dont les planches attendent que la fenêtre soit close.</summary>
    private TaleResource? _ending;

    /// <summary>Le but du chapitre, sous le cadre du héros, quand personne ne lui apprend plus rien.</summary>
    private string ChapterText()
        => Stories.FirstOrDefault(s => s.IsChapter && (s.AfterLoss || _stories.IsStarted(s.Id)) && !_stories.IsOver(s.Id)) is { } story && CurrentStep(story) is { } step
            ? step.Dungeon.Length > 0 && !step.IsTrial && IsUnlocked(step) ? $"À l'entrée : {GameTranslation.Say(step.Prompt)}" : GoalOf(step)
            : string.Empty;

    /// <summary>Les dernières planches, puis ce que le héros a fait jusque-là. Le jeu continue ensuite où il en était.</summary>
    private async System.Threading.Tasks.Task PlayEnding(TaleResource story)
    {
        if (_changingRoom || story.Ending is not { } pages)
        {
            return;
        }

        _ending = null;
        _changingRoom = true;
        StopWalking();
        await Curtain(1f, 0.6);
        var screen = new ChapterScreen { Name = "ChapterScreen" };
        AddChild(screen);
        await screen.Play(pages, new (string, string, string)[]
        {
            ("sleep", $"{Today + 1}", "jours"),
            ("down", $"{_dungeonSites.Count(d => _trophies.Has(d.Data.Id))}", "donjons vidés"),
            ("check", $"{_questsDone}", "quêtes rendues"),
            ("wait", $"{(int)(PlaySeconds / 3600)} h", "de jeu"),
        });
        screen.QueueFree();
        _changingRoom = false;
        Log.Info(LogCategory, $"Fin de chapitre : {story.Id}.");
        SaveNow();
        await Curtain(0f, 0.8);
    }
}
