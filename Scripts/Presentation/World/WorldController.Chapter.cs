using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.Town;
using Isekai.Presentation.UI;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Journal;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Town;

namespace Isekai.Presentation.World;

/// <summary>
/// Le chapitre 1 selon l'auteur (Docs/lore.md, §1) : la première mort remplace Hilda, et personne ne s'en aperçoit ; puis on
/// entre dans un ordre, par trois épreuves, pour ouvrir la bibliothèque du roi. Les textes sont dans <c>Data/Story/</c> ;
/// ici, ce que l'histoire change dans le monde. Règles : <see cref="Erasures"/>, <see cref="OrderTrial"/>.
/// </summary>
public partial class WorldController
{
    private const string QuarryId = "carriere";

    private Erasures _erasures = new();

    /// <summary>Hilda n'est plus Hilda : son coin est rangé à l'envers, comme vu dans un miroir.</summary>
    private bool IsOtherHilda => _erasures.IsGone(Erasures.First);

    /// <summary>Tant que le rôdeur de Hilda le suit, le héros s'évanouit : il ne meurt pas, et personne ne disparaît.</summary>
    private bool IsFaint => !IsGuest && (!_tutorial.IsDone || _watcher.IsWatching(PlaySeconds));

    // ───────────────────────────── Ceux qu'on remplace ─────────────────────────────

    /// <summary>Le héros est mort : quelqu'un prend la place de quelqu'un. Rien ne l'annonce.</summary>
    private void Erase()
    {
        if (IsGuest || IsFaint)
        {
            return;
        }

        var others = new List<string>();
        InEachVillage(_ => others.AddRange(Villagers.Where(v => v.Data.Other is not null).Select(v => v.Data.Id)));
        if (_erasures.Take(others, Seed) is not { } gone)
        {
            return;
        }

        Log.Info(LogCategory, $"Remplacé : {gone}.");
        if (gone == Erasures.First)
        {
            ClearTrainingCentre();
            BuildTrainingCentre();
            RefreshObjective();
            return;
        }

        InEachVillage(_ =>
        {
            if (Villagers.FirstOrDefault(v => v.Data.Id == gone) is { } villager)
            {
                Reface(villager);
            }
        });
    }

    /// <summary>Le même nom, les mêmes gestes, une autre personne : un autre modèle, et tout son monde de l'autre main.</summary>
    private static UnitVisualResource OtherSelf(UnitVisualResource visual, PackedScene model)
    {
        var other = (UnitVisualResource)visual.Duplicate();
        other.Model = model;
        other.Mirrored = true;
        return other;
    }

    private UnitVisualResource LookOf(VillagerResource data)
        => data.IsKin ? Looks.AsKin(data.Visual!, _look) : data.Other is { } other && _erasures.IsGone(data.Id) ? OtherSelf(data.Visual!, other) : data.Visual!;

    private void Reface(Villager villager)
    {
        bool shown = villager.View.Visible;
        villager.View.QueueFree();
        villager.View = NewVillagerView(villager.Data, out Node3D? carried);
        villager.Carried = carried;
        PutInPlace(villager);
        villager.View.Visible = shown;
    }

    private UnitView NewVillagerView(VillagerResource data, out Node3D? carried)
    {
        UnitView view = UnitView.Create(LookOf(data), data.Id);
        AddChild(view);
        view.SetLabel(data.Name, new Color(1f, 0.86f, 0.55f));
        carried = data.Carried is { } item ? view.Carry(item, data.CarriedAt) : null;
        return view;
    }

    /// <summary>Un habitant remplacé connaît le héros depuis toujours. Il insiste un peu.</summary>
    private string? OtherTalk(Villager villager)
        => villager.Data.Other is not null && _erasures.IsGone(villager.Data.Id) && _talkRandom.Next(0, 3) == 0
            ? new[] { "« On se connaît bien, tous les deux. Depuis toujours. N’est-ce pas ? »", "« Tu me regardes comme si c’était la première fois. C’est mignon. »", "« J’ai toujours habité ici. Toujours. Pourquoi tu ne dis rien ? »" }[villager.Index % 3]
            : null;

    // ───────────────────────────── La Carrière ─────────────────────────────

    /// <summary>
    /// Qui n'est jamais mort le fera ici : la Carrière lui tombe dessus, une fois vidée. Il garde ce qu'il a pris.
    /// Elle attend qu'il en ait fini avec ses premiers jours : cette mort-là est écrite, elle ne doit pas lui voler la première Hilda.
    /// </summary>
    private bool WillCollapse
        => !IsGuest && !IsFaint && FirstStep is null && !_erasures.HasBegun && _delver is null && _dungeon is { } site
            && (_trophies.Has(QuarryId) || (site.Data.Id == QuarryId && _denCleared));

    /// <summary>Le héros remonte d'un donjon.</summary>
    private void ClimbOut() => _ = WillCollapse ? Collapse() : ThroughTheDoor(LeaveDen);

    private async Task Collapse()
    {
        if (_changingRoom)
        {
            return;
        }

        _changingRoom = true;
        StopWalking();
        HexCoord fallenAt = _heroCell;
        for (int i = 0; i < 4; i++)
        {
            CameraRig.AddTrauma(0.35f + (i * 0.15f));
            Game.Instance.Audio.Play(Sfx.BodyStone, i * 2f, 0.7f - (i * 0.1f));
            await ToSignal(GetTree().CreateTimer(0.35), SceneTreeTimer.SignalName.Timeout);
        }

        _deathScreen.Begin("La roche a cédé au-dessus de toi");
        Game.Instance.Audio.Play(Sfx.Fall, 4f, 0.6f);
        await ToSignal(GetTree().CreateTimer(1.3), SceneTreeTimer.SignalName.Timeout);
        LeaveDen();
        _changingRoom = false;
        _awaitingReturn = true;
        _heroHp = System.Math.Max(1, Mathf.CeilToInt(MaxHeroHp * 0.4f));
        ChooseReturn(fallenAt, "Ton sac est encore sur ton dos, plein. C’est bien la seule chose qui soit restée en place.");
    }

    // ───────────────────────────── Les ordres ─────────────────────────────

    private TaleResource? Chapter => Stories.FirstOrDefault(s => s.IsChapter);

    /// <summary>La branche où le héros s'est inscrit, dans le seul ordre qu'il rejoindra.</summary>
    private BranchResource? Branch
        => Chapter is { } story
            ? story.Steps.SelectMany(s => s.Choices).FirstOrDefault(c => c.Branch is not null && _stories.Chose(story.Id, c.Id))?.Branch
            : null;

    private bool IsInAnOrder => HasPerk(StoryPerk.OrderMember);

    /// <summary>L'épreuve en cours : son étape, et la façon de se battre que demande la branche.</summary>
    private (TaleResource Story, StoryStepResource Step, ClauseResource Rule, BranchResource Branch)? Trial
        => Chapter is { } story && CurrentStep(story) is { IsTrial: true } step && Branch is { } branch
            && story.Steps.Where(s => s.IsTrial).ToList().IndexOf(step) is var rank && rank < branch.Trials.Count
                ? (story, step, branch.Trials[rank], branch) : null;

    /// <summary>L'épreuve se passe dans le donjon où l'on est.</summary>
    private bool IsTrialHere => Trial is { } trial && (_outingHome ?? _dungeon)?.Data.Id == trial.Step.Dungeon;

    private static OrderTrial ToTrial((TaleResource Story, StoryStepResource Step, ClauseResource Rule, BranchResource Branch) trial)
        => new(trial.Branch.Family, trial.Rule.ToDefinition(), trial.Step.TrialLevels);

    private static string Manner(ClauseResource rule, BranchResource branch) => $"{GameTranslation.Say(rule.Short)}, {GameTranslation.Say(branch.Name)}";

    /// <summary>Ce que l'écran rappelle pendant un combat qui peut compter pour l'épreuve.</summary>
    private (string Text, FightGoalState State) TrialReminder()
    {
        if (!IsTrialHere || Trial is not { } trial)
        {
            return (string.Empty, FightGoalState.Open);
        }

        ClauseDefinition rule = trial.Rule.ToDefinition();
        bool holds = rule.Holds(_facts);
        return ($"{GameTranslation.Say("Épreuve")} : {Manner(trial.Rule, trial.Branch)}", rule.IsFeat ? (holds ? FightGoalState.Reached : FightGoalState.Open) : holds ? FightGoalState.Open : FightGoalState.Missed);
    }

    /// <summary>Un combat gagné dans le bon donjon : l'ordre le prend, ou le héros recommence quand il veut.</summary>
    private IEnumerable<string> JudgeTrial(CombatSession session, Combatant hero)
    {
        if (session.Outcome != CombatOutcome.Victory || !IsTrialHere || Trial is not { } trial)
        {
            yield break;
        }

        string manner = Manner(trial.Rule, trial.Branch);
        List<string> families = _facts.Cards.SelectMany(c => FamilyOf(c).Split('+')).Distinct().ToList();
        switch (ToTrial(trial).Judge(_facts, families, session.Combatants.Where(c => c.Team != hero.Team && !c.IsAlive).Select(c => c.Level)))
        {
            case TrialVerdict.Passed:
                StoryChoiceResource done = trial.Step.Choices[0];
                _stories.Choose(trial.Story.Plan, _guild.Rank, done.Id);
                Note(NoteKind.Step, $"Histoire {trial.Story.Id} : {done.Id}");
                Log.Info(LogCategory, $"Histoire {trial.Story.Id} : {done.Id}.");
                yield return $"ÉPREUVE TENUE : {manner}.";
                break;
            case TrialVerdict.TooEasy:
                yield return "Épreuve : ceux-là étaient trop faibles pour compter.";
                break;
            default:
                yield return $"Épreuve ({manner}) : pas cette fois. Tu peux réessayer.";
                break;
        }
    }

    /// <summary>Ce qu'il y a à faire, pour l'écran et le carnet.</summary>
    private string GoalOf(StoryStepResource step)
        => step.IsTrial && Trial is { } trial && trial.Step == step ? $"{GameTranslation.Say(step.Goal)} : {Manner(trial.Rule, trial.Branch)}" : step.Goal;

    // ───────────────────────────── La bibliothèque ─────────────────────────────

    /// <summary>L'étape qui se lit sur cet objet, dans cette maison.</summary>
    private (TaleResource Story, StoryStepResource Step)? StoryAt(HouseView house, string interactionId)
    {
        foreach (TaleResource story in Stories)
        {
            if (CurrentStep(story) is { } step && step.Spot == $"{house.Place}/{interactionId}")
            {
                return (story, step);
            }
        }

        return null;
    }
}
