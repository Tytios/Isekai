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
/// <param name="Prey">Espèce à chasser pour qu'on puisse s'y mettre (vide : aucune).</param>
/// <param name="Kills">Combien il faut en abattre.</param>
/// <param name="NeedsDone">Nombre d'autres chantiers à finir d'abord.</param>
public sealed record WorkPlan(string Id, int Copper, IReadOnlyDictionary<string, int> Materials, int Days, string After = "", string Prey = "", int Kills = 0, int NeedsDone = 0);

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

    /// <summary>Bêtes abattues pour lui.</summary>
    public int Kills { get; init; }

    /// <summary>Le héros a lu ce qu'on y demande : c'est dans son carnet.</summary>
    public bool Noted { get; init; }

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

        return (plan.After.Length > 0 && StageOf(plan.After, day) != WorkStage.Done) || DoneCount(day) < plan.NeedsDone ? WorkStage.Waiting : WorkStage.Open;
    }

    /// <summary>Chantiers finis.</summary>
    public int DoneCount(int day) => _plans.Count(p => _works[p.Id].StartedDay is { } started && day >= started + p.Days);

    // ───────────────────────────── Quêtes ─────────────────────────────

    public bool IsNoted(string id) => _works[id].Noted;

    /// <summary>Le héros prend note de ce qu'on demande ici.</summary>
    public void Note(string id) => _works[id] = _works[id] with { Noted = true };

    /// <summary>Bêtes qu'il reste à abattre.</summary>
    public int KillsLeft(string id) => Math.Max(0, PlanOf(id).Kills - _works[id].Kills);

    /// <summary>Une bête de moins : elle compte pour tous les lieux qui l'attendaient, lus ou non. Renvoie lesquels.</summary>
    public IReadOnlyList<string> RecordKill(string species, int day)
    {
        List<string> helped = _plans.Where(p => p.Prey == species && KillsLeft(p.Id) > 0 && StageOf(p.Id, day) is (WorkStage.Open or WorkStage.Waiting)).Select(p => p.Id).ToList();
        helped.ForEach(id => _works[id] = _works[id] with { Kills = _works[id].Kills + 1 });
        return helped;
    }

    /// <summary>Tout est réuni et le héros est sur place : on s'y met. Faux s'il manque encore quelque chose.</summary>
    public bool Finish(string id, int day)
    {
        if (StageOf(id, day) != WorkStage.Open || !IsFunded(id))
        {
            return false;
        }

        Start(id, day);
        return true;
    }

    // ───────────────────────────── Dons ─────────────────────────────

    /// <summary>Jours de travail qui restent.</summary>
    public int DaysLeft(string id, int day) => _works[id].StartedDay is { } started ? Math.Max(0, started + PlanOf(id).Days - day) : PlanOf(id).Days;

    public int CopperLeft(string id) => Left(PlanOf(id).Copper, _works[id].Copper, _works[id].Helps);

    public int MaterialLeft(string id, string item) => Left(PlanOf(id).Materials.GetValueOrDefault(item), _works[id].Materials.GetValueOrDefault(item), _works[id].Helps);

    /// <summary>Tout est-il réuni ?</summary>
    public bool IsFunded(string id) => CopperLeft(id) == 0 && KillsLeft(id) == 0 && PlanOf(id).Materials.Keys.All(m => MaterialLeft(id, m) == 0);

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

    /// <summary>Donne des matériaux, même pour un lieu qui attend son tour ; renvoie ce qui est vraiment pris.</summary>
    /// <param name="id">Le lieu.</param>
    /// <param name="item">Ce qu'on donne.</param>
    /// <param name="count">Combien, au plus.</param>
    /// <param name="day">Le jour.</param>
    /// <param name="start">Faux : on pose seulement, l'ouvrage commencera quand le héros le dira (<see cref="Finish"/>).</param>
    public int GiveMaterial(string id, string item, int count, int day, bool start = true)
    {
        int taken = StageOf(id, day) is WorkStage.Open or WorkStage.Waiting ? Math.Clamp(count, 0, MaterialLeft(id, item)) : 0;
        if (taken > 0)
        {
            WorkSave work = _works[id];
            _works[id] = work with { Materials = new Dictionary<string, int>(work.Materials) { [item] = work.Materials.GetValueOrDefault(item) + taken } };
            Favourite = id;
            if (start && StageOf(id, day) == WorkStage.Open)
            {
                Start(id, day);
            }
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
