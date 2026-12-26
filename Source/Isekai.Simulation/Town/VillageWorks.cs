using System;
using System.Collections.Generic;
using System.Linq;

namespace Isekai.Simulation.Town;

/// <summary>Un chantier que le village aimerait mener.</summary>
/// <param name="Id">Identifiant stable (sauvegarde).</param>
/// <param name="Copper">Ce qu'il coûte, en pièces de cuivre.</param>
/// <param name="Materials">Les matériaux qu'il demande.</param>
/// <param name="Days">Jours de travail, une fois tout réuni.</param>
/// <param name="After">Chantier à finir d'abord (vide : aucun).</param>
public sealed record WorkPlan(string Id, int Copper, IReadOnlyDictionary<string, int> Materials, int Days, string After = "");

/// <summary>Où en est un chantier.</summary>
public enum WorkStage
{
    /// <summary>Un autre doit être fini avant.</summary>
    Waiting,

    /// <summary>On réunit de quoi le faire.</summary>
    Open,

    /// <summary>Tout est là : les gens travaillent.</summary>
    Building,

    Done,
}

/// <summary>Sauvegarde d'un chantier.</summary>
public sealed record WorkSave
{
    public int Copper { get; init; }

    public Dictionary<string, int> Materials { get; init; } = new();

    /// <summary>Coups de main du village, un par quête rendue.</summary>
    public int Helps { get; init; }

    /// <summary>Jour où tout fut réuni (<c>null</c> : pas encore).</summary>
    public int? StartedDay { get; init; }

    /// <summary>Dernier jour où le héros en a profité (−1 : jamais).</summary>
    public int DailyDay { get; init; } = -1;

    /// <summary>Les gens savent qu'il est fini.</summary>
    public bool Announced { get; init; }
}

/// <summary>Sauvegarde des chantiers d'un village.</summary>
public sealed record VillageWorksSave
{
    public Dictionary<string, WorkSave> Works { get; init; } = new();

    /// <summary>Celui que le héros a soutenu en dernier : les coups de main y vont.</summary>
    public string Favourite { get; init; } = string.Empty;
}

/// <summary>
/// Les travaux d'un village : le héros donne du cuivre et des matériaux, et chaque quête rendue pousse les gens à
/// retrousser leurs manches. Les deux mènent au même endroit : on peut tout bâtir sans rien payer, en rendant service.
/// </summary>
/// <remarks>Tout se déduit du jour et de l'état sauvé : personne n'a besoin d'être là pour qu'un chantier avance.</remarks>
public sealed class VillageWorks
{
    /// <summary>Part du coût que couvre un coup de main : sept quêtes suffisent à bâtir n'importe quoi.</summary>
    public const double HelpShare = 0.15;

    private readonly List<WorkPlan> _plans;
    private readonly Dictionary<string, WorkSave> _works;

    public VillageWorks(IEnumerable<WorkPlan> plans, VillageWorksSave? save = null)
    {
        _plans = plans.ToList();
        _works = _plans.ToDictionary(p => p.Id, p => save?.Works.GetValueOrDefault(p.Id) ?? new WorkSave());
        Favourite = save?.Favourite ?? string.Empty;
    }

    public IReadOnlyList<WorkPlan> Plans => _plans;

    public string Favourite { get; private set; }

    public VillageWorksSave Capture() => new() { Works = new Dictionary<string, WorkSave>(_works), Favourite = Favourite };

    public WorkStage StageOf(string id, int day)
    {
        WorkPlan plan = PlanOf(id);
        WorkSave work = _works[id];
        if (work.StartedDay is { } started)
        {
            return day >= started + plan.Days ? WorkStage.Done : WorkStage.Building;
        }

        return plan.After.Length > 0 && StageOf(plan.After, day) != WorkStage.Done ? WorkStage.Waiting : WorkStage.Open;
    }

    /// <summary>Jours de travail qui restent.</summary>
    public int DaysLeft(string id, int day) => _works[id].StartedDay is { } started ? Math.Max(0, started + PlanOf(id).Days - day) : PlanOf(id).Days;

    public int CopperLeft(string id) => Left(PlanOf(id).Copper, _works[id].Copper, _works[id].Helps);

    public int MaterialLeft(string id, string item) => Left(PlanOf(id).Materials.GetValueOrDefault(item), _works[id].Materials.GetValueOrDefault(item), _works[id].Helps);

    /// <summary>Tout est-il réuni ?</summary>
    public bool IsFunded(string id) => CopperLeft(id) == 0 && PlanOf(id).Materials.Keys.All(m => MaterialLeft(id, m) == 0);

    /// <summary>Donne du cuivre ; renvoie ce qui est vraiment pris (jamais plus qu'il n'en faut).</summary>
    public int GiveCopper(string id, int copper, int day)
    {
        int taken = StageOf(id, day) == WorkStage.Open ? Math.Clamp(copper, 0, CopperLeft(id)) : 0;
        if (taken > 0)
        {
            _works[id] = _works[id] with { Copper = _works[id].Copper + taken };
            Support(id, day);
        }

        return taken;
    }

    /// <summary>Donne des matériaux ; renvoie ce qui est vraiment pris.</summary>
    public int GiveMaterial(string id, string item, int count, int day)
    {
        int taken = StageOf(id, day) == WorkStage.Open ? Math.Clamp(count, 0, MaterialLeft(id, item)) : 0;
        if (taken > 0)
        {
            WorkSave work = _works[id];
            _works[id] = work with { Materials = new Dictionary<string, int>(work.Materials) { [item] = work.Materials.GetValueOrDefault(item) + taken } };
            Support(id, day);
        }

        return taken;
    }

    /// <summary>
    /// Le héros a rendu service au village : les gens s'y mettent aussi. Leur peine va au chantier qu'il soutient, sinon
    /// au premier ouvert. Renvoie lequel (<c>null</c> : plus rien à faire).
    /// </summary>
    public string? Help(int day)
    {
        List<string> open = _plans.Select(p => p.Id).Where(id => StageOf(id, day) == WorkStage.Open).ToList();
        if (open.Count == 0)
        {
            return null;
        }

        string helped = open.Contains(Favourite) ? Favourite : open[0];
        _works[helped] = _works[helped] with { Helps = _works[helped].Helps + 1 };
        Start(helped, day);
        return helped;
    }

    /// <summary>Les chantiers finis dont personne n'a encore parlé ; chacun n'est rendu qu'une fois.</summary>
    public IReadOnlyList<string> TakeFinished(int day)
    {
        List<string> news = _plans.Select(p => p.Id).Where(id => !_works[id].Announced && StageOf(id, day) == WorkStage.Done).ToList();
        news.ForEach(id => _works[id] = _works[id] with { Announced = true });
        return news;
    }

    /// <summary>Un chantier fini rend un petit service par jour ; faux s'il a déjà servi aujourd'hui.</summary>
    public bool TakeDaily(string id, int day)
    {
        if (StageOf(id, day) != WorkStage.Done || _works[id].DailyDay == day)
        {
            return false;
        }

        _works[id] = _works[id] with { DailyDay = day };
        return true;
    }

    private void Support(string id, int day)
    {
        Favourite = id;
        Start(id, day);
    }

    private void Start(string id, int day)
    {
        if (_works[id].StartedDay is null && IsFunded(id))
        {
            _works[id] = _works[id] with { StartedDay = day };
        }
    }

    private static int Left(int cost, int given, int helps) => Math.Max(0, (int)Math.Ceiling((cost * (1 - (HelpShare * helps))) - 1e-9) - given);

    private WorkPlan PlanOf(string id) => _plans.First(p => p.Id == id);
}
