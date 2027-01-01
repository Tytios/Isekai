using System;
using System.Collections.Generic;
using System.Linq;

namespace Isekai.Simulation.Town;

/// <summary>Un choix d'une histoire.</summary>
/// <param name="Id">Identifiant, unique dans l'histoire : c'est lui qu'on retient.</param>
/// <param name="Next">Étape suivante (vide : l'histoire est finie).</param>
/// <param name="After">Il ne se propose que si l'on a fait l'un de ces choix avant (vide : toujours).</param>
public sealed record StoryChoicePlan(string Id, string Next, IReadOnlyList<string> After)
{
    /// <summary>Il coûte quelque chose : on peut ne pas pouvoir le faire.</summary>
    public bool Costs { get; init; }
}

/// <summary>Une piste d'enquête : on les suit dans l'ordre qu'on veut, et l'on peut conclure sans les avoir toutes.</summary>
/// <param name="Id">Identifiant, unique dans l'histoire : un choix peut l'attendre comme un autre choix.</param>
/// <param name="After">Elle ne se montre qu'après l'une de ces pistes ou l'un de ces choix (vide : tout de suite).</param>
public sealed record StoryLeadPlan(string Id, IReadOnlyList<string> After);

/// <summary>Une étape : quelqu'un à voir ou un endroit où aller, et ce qu'on peut y décider.</summary>
/// <param name="Id">Identifiant, unique dans l'histoire.</param>
/// <param name="Choices">Choix possibles.</param>
public sealed record StoryStepPlan(string Id, IReadOnlyList<StoryChoicePlan> Choices)
{
    /// <summary>Espèce à vaincre avant de pouvoir choisir (vide : rien).</summary>
    public string Prey { get; init; } = string.Empty;

    public int PreyCount { get; init; }

    public IReadOnlyList<StoryLeadPlan> Leads { get; init; } = Array.Empty<StoryLeadPlan>();

    /// <summary>Pistes à suivre avant de pouvoir conclure.</summary>
    public int Enough { get; init; }
}

/// <summary>Une histoire en plusieurs étapes. La première étape la fait commencer.</summary>
public sealed record StoryPlan(string Id, AdventurerRank MinRank, IReadOnlyList<StoryStepPlan> Steps)
{
    /// <summary>Ce qui cloche dans l'écriture : une étape sans issue, un choix qui ne mène nulle part…</summary>
    public IEnumerable<string> Problems()
    {
        List<string> steps = Steps.Select(s => s.Id).ToList();
        List<string> choices = Steps.SelectMany(s => s.Choices).Select(c => c.Id).Concat(Steps.SelectMany(s => s.Leads).Select(l => l.Id)).ToList();
        foreach (string twice in steps.Concat(choices).GroupBy(id => id, StringComparer.Ordinal).Where(g => g.Count() > 1).Select(g => g.Key))
        {
            yield return $"« {twice} » sert deux fois";
        }

        foreach (StoryStepPlan step in Steps)
        {
            // Un choix toujours ouvert, ou de quoi répondre à chacune des réponses d'une étape d'avant (chaque ordre a son maître).
            List<string> answered = step.Choices.Where(c => !c.Costs).SelectMany(c => c.After).ToList();
            if (!step.Choices.Any(c => c.After.Count == 0 && !c.Costs)
                && !Steps.TakeWhile(s => s != step).Any(s => s.Choices.Count > 0 && s.Choices.All(c => answered.Contains(c.Id))))
            {
                yield return $"{step.Id} : on peut y rester bloqué";
            }

            List<string> known = Steps.TakeWhile(s => s != step).SelectMany(s => s.Choices.Select(c => c.Id).Concat(s.Leads.Select(l => l.Id))).ToList();
            // Les pistes se découvrent l'une l'autre : on suit la chaîne jusqu'à ce que plus rien ne s'ouvre.
            var open = new HashSet<string>(StringComparer.Ordinal);
            while (step.Leads.Where(l => !open.Contains(l.Id) && (l.After.Count == 0 || l.After.Any(a => known.Contains(a) || open.Contains(a)))).ToList() is { Count: > 0 } more)
            {
                more.ForEach(l => open.Add(l.Id));
            }

            foreach (StoryLeadPlan closed in step.Leads.Where(l => !open.Contains(l.Id)))
            {
                yield return $"{closed.Id} : rien ne mène à cette piste";
            }

            if (step.Enough > step.Leads.Count(l => l.After.Count == 0))
            {
                yield return $"{step.Id} : pas assez de pistes ouvertes pour conclure";
            }

            known.AddRange(open);
            foreach (StoryChoicePlan choice in step.Choices)
            {
                if (choice.Next.Length > 0 && steps.IndexOf(choice.Next) <= steps.IndexOf(step.Id))
                {
                    yield return $"{choice.Id} : mène à « {choice.Next} », qui n'est pas plus loin dans l'histoire";
                }

                foreach (string before in choice.After.Where(a => !known.Contains(a)))
                {
                    yield return $"{choice.Id} : attend « {before} », qu'on n'a pas pu choisir avant";
                }
            }
        }

        foreach (string lost in steps.Skip(1).Where(id => !Steps.SelectMany(s => s.Choices).Any(c => c.Next == id)))
        {
            yield return $"{lost} : aucun choix n'y mène";
        }
    }
}

/// <summary>Où en est une histoire commencée (sauvegardé tel quel).</summary>
public sealed record StorySave
{
    /// <summary>Étape en cours (vide : l'histoire est finie).</summary>
    public string Step { get; init; } = string.Empty;

    /// <summary>Bêtes vaincues depuis le début de l'étape.</summary>
    public int Slain { get; init; }

    /// <summary>Choix faits, dans l'ordre.</summary>
    public List<string> Path { get; init; } = new();

    /// <summary>Pistes suivies, dans l'ordre.</summary>
    public List<string> Seen { get; init; } = new();
}

/// <summary>
/// Les histoires du héros (notes de conception §10.11) : où il en est de chacune, et ce qu'il a choisi. Un choix ne se
/// reprend pas ; il ouvre ou ferme ceux d'après, et le pays s'en souvient.
/// </summary>
public sealed class StoryLog
{
    private readonly Dictionary<string, StorySave> _stories;

    public StoryLog(IReadOnlyDictionary<string, StorySave>? save = null)
        => _stories = save is null ? new(StringComparer.Ordinal) : new(save, StringComparer.Ordinal);

    public Dictionary<string, StorySave> Capture() => new(_stories, StringComparer.Ordinal);

    public bool IsStarted(string story) => _stories.ContainsKey(story);

    public bool IsOver(string story) => _stories.TryGetValue(story, out StorySave? save) && save.Step.Length == 0;

    /// <summary>Choix faits dans cette histoire, dans l'ordre.</summary>
    public IReadOnlyList<string> PathOf(string story) => _stories.TryGetValue(story, out StorySave? save) ? save.Path : Array.Empty<string>();

    /// <summary>Pistes suivies dans cette histoire, dans l'ordre.</summary>
    public IReadOnlyList<string> SeenIn(string story) => _stories.TryGetValue(story, out StorySave? save) ? save.Seen : Array.Empty<string>();

    /// <summary>Le héros l'a choisi, ou l'a appris.</summary>
    private bool Knows(string story, string id) => Chose(story, id) || SeenIn(story).Contains(id);

    private bool IsOpen(string story, IReadOnlyList<string> after) => after.Count == 0 || after.Any(a => Knows(story, a));

    /// <summary>Pistes connues de l'étape en cours, suivies ou non.</summary>
    public IReadOnlyList<StoryLeadPlan> Leads(StoryPlan plan, AdventurerRank rank)
        => StepOf(plan, rank) is { } step ? step.Leads.Where(l => IsOpen(plan.Id, l.After)).ToList() : Array.Empty<StoryLeadPlan>();

    /// <summary>Pistes qu'il manque pour oser conclure.</summary>
    public int LeadsShort(StoryPlan plan, AdventurerRank rank)
        => StepOf(plan, rank) is { } step ? Math.Max(0, step.Enough - step.Leads.Count(l => SeenIn(plan.Id).Contains(l.Id))) : 0;

    /// <summary>Suit une piste.</summary>
    /// <returns>Faux si elle ne s'offre pas, ou si c'est déjà fait.</returns>
    public bool Follow(StoryPlan plan, AdventurerRank rank, string lead)
    {
        if (!Leads(plan, rank).Any(l => l.Id == lead) || SeenIn(plan.Id).Contains(lead))
        {
            return false;
        }

        StorySave save = _stories.GetValueOrDefault(plan.Id) ?? new StorySave { Step = plan.Steps[0].Id };
        _stories[plan.Id] = save with { Seen = save.Seen.Append(lead).ToList() };
        return true;
    }

    public bool Chose(string story, string choice) => PathOf(story).Contains(choice);

    /// <summary>L'étape qui attend le héros ; aucune si l'histoire est finie, ou si son rang ne l'ouvre pas encore.</summary>
    public StoryStepPlan? StepOf(StoryPlan plan, AdventurerRank rank)
        => _stories.TryGetValue(plan.Id, out StorySave? save)
            ? plan.Steps.FirstOrDefault(s => s.Id == save.Step)
            : rank >= plan.MinRank ? plan.Steps[0] : null;

    /// <summary>Bêtes qu'il reste à vaincre avant de pouvoir choisir.</summary>
    public int PreyLeft(StoryPlan plan, AdventurerRank rank)
        => StepOf(plan, rank) is { Prey.Length: > 0 } step ? Math.Max(0, step.PreyCount - (_stories.TryGetValue(plan.Id, out StorySave? save) ? save.Slain : 0)) : 0;

    /// <summary>Ce que le héros peut décider maintenant.</summary>
    public IReadOnlyList<StoryChoicePlan> Options(StoryPlan plan, AdventurerRank rank)
        => StepOf(plan, rank) is not { } step || PreyLeft(plan, rank) > 0 || LeadsShort(plan, rank) > 0
            ? Array.Empty<StoryChoicePlan>()
            : step.Choices.Where(c => IsOpen(plan.Id, c.After)).ToList();

    /// <summary>Le héros a choisi : c'est écrit, et l'on passe à la suite.</summary>
    /// <returns>Faux si ce choix ne s'offre pas à lui.</returns>
    public bool Choose(StoryPlan plan, AdventurerRank rank, string choice)
    {
        if (Options(plan, rank).FirstOrDefault(c => c.Id == choice) is not { } made)
        {
            return false;
        }

        _stories[plan.Id] = new StorySave { Step = made.Next, Path = PathOf(plan.Id).Append(choice).ToList(), Seen = SeenIn(plan.Id).ToList() };
        return true;
    }

    /// <summary>Une bête est tombée : elle compte pour les histoires qui l'attendent.</summary>
    public void Slay(IEnumerable<StoryPlan> plans, string species)
    {
        foreach (StoryPlan plan in plans)
        {
            if (_stories.TryGetValue(plan.Id, out StorySave? save) && plan.Steps.FirstOrDefault(s => s.Id == save.Step)?.Prey == species)
            {
                _stories[plan.Id] = save with { Slain = save.Slain + 1 };
            }
        }
    }
}
