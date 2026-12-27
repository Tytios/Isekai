using System;
using System.Collections.Generic;
using System.Linq;

namespace Isekai.Simulation.Town;

/// <summary>Une étape : des choses à trouver, ou une chasse.</summary>
public sealed record FavourStep(IReadOnlyDictionary<string, int> Materials, string Prey = "", int Kills = 0);

/// <summary>Une petite suite de services pour quelqu'un.</summary>
/// <param name="Id">Identifiant (sauvegarde).</param>
/// <param name="Who">L'habitant.</param>
/// <param name="Steps">Étapes, dans l'ordre.</param>
public sealed record FavourPlan(string Id, string Who, IReadOnlyList<FavourStep> Steps);

/// <summary>Où l'on en est (sauvegardé tel quel).</summary>
public sealed record FavourSave
{
    public int Step { get; init; }

    /// <summary>On a écouté la demande : elle est au carnet, et la chasse compte.</summary>
    public bool Heard { get; init; }

    public int Slain { get; init; }

    /// <summary>Jour où la suite se raconte.</summary>
    public int From { get; init; }
}

/// <summary>
/// Les services que demandent les gens revenus dans un village relevé (notes de conception §11.16) : rien d'urgent, rien
/// qu'on puisse rater. La suite vient toujours le lendemain : on a une raison de repasser.
/// </summary>
public sealed class Favours
{
    private readonly List<FavourPlan> _plans;
    private readonly Dictionary<string, FavourSave> _state;

    public Favours(IEnumerable<FavourPlan> plans, IReadOnlyDictionary<string, FavourSave>? save = null)
    {
        _plans = plans.ToList();
        _state = _plans.ToDictionary(p => p.Id, p => save?.GetValueOrDefault(p.Id) ?? new FavourSave());
    }

    public Dictionary<string, FavourSave> Capture() => new(_state);

    public bool IsOver(string id) => _state[id].Step >= PlanOf(id).Steps.Count;

    public int StepOf(string id) => _state[id].Step;

    public bool IsHeard(string id) => _state[id].Heard;

    /// <summary>Quelqu'un a-t-il quelque chose à demander, ou à recevoir, ce jour-là ?</summary>
    public bool IsOpen(string id, int day) => !IsOver(id) && day >= _state[id].From;

    public void Hear(string id) => _state[id] = _state[id] with { Heard = true };

    public int KillsLeft(string id) => IsOver(id) ? 0 : Math.Max(0, Now(id).Kills - _state[id].Slain);

    /// <summary>Une bête est tombée : elle compte pour chaque demande déjà entendue.</summary>
    public IReadOnlyList<string> RecordKill(string species)
    {
        List<string> helped = _plans.Select(p => p.Id).Where(id => IsHeard(id) && KillsLeft(id) > 0 && Now(id).Prey == species).ToList();
        helped.ForEach(id => _state[id] = _state[id] with { Slain = _state[id].Slain + 1 });
        return helped;
    }

    /// <summary>Tout y est.</summary>
    /// <param name="id">La suite.</param>
    /// <param name="owned">Combien le héros en a.</param>
    public bool IsReady(string id, Func<string, int> owned) => !IsOver(id) && IsHeard(id) && KillsLeft(id) == 0 && Now(id).Materials.All(m => owned(m.Key) >= m.Value);

    /// <summary>L'étape est faite ; la suivante attend demain.</summary>
    /// <returns>Ce qu'il faut prendre dans le sac.</returns>
    public IReadOnlyDictionary<string, int> Finish(string id, int day)
    {
        FavourStep done = Now(id);
        _state[id] = new FavourSave { Step = _state[id].Step + 1, From = day + 1 };
        return done.Materials;
    }

    private FavourPlan PlanOf(string id) => _plans.First(p => p.Id == id);

    private FavourStep Now(string id) => PlanOf(id).Steps[_state[id].Step];
}
