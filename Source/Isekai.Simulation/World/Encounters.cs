using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;

namespace Isekai.Simulation.World;

/// <summary>Une rencontre possible en chemin.</summary>
/// <param name="Id">Identifiant stable.</param>
/// <param name="From">À partir de cette heure.</param>
/// <param name="To">Jusqu'à cette heure (plus petite que <paramref name="From"/> : la nuit passe minuit).</param>
/// <param name="ByRoad">Au bord d'une route ; sinon, loin d'elles.</param>
public sealed record EncounterPlan(string Id, double From, double To, bool ByRoad)
{
    public bool FitsHour(double hour) => From <= To ? hour >= From && hour < To : hour >= From || hour < To;
}

/// <summary>Où en sont les rencontres de voyage (sauvegardé tel quel).</summary>
public sealed record EncounterState
{
    /// <summary>Dernier quart de journée tiré : on ne tire qu'une fois par quart.</summary>
    public int Slot { get; init; } = -1;

    /// <summary>La rencontre qui attend, s'il y en a une.</summary>
    public string? Id { get; init; }

    public int CellQ { get; init; }

    public int CellR { get; init; }

    /// <summary>Jour de la dernière fois, par rencontre.</summary>
    public Dictionary<string, int> Met { get; init; } = new();
}

/// <summary>
/// Rencontres de voyage sans combat (demande de l'auteur du 25/12/2026) : quelqu'un, ou quelque chose, au bord du chemin.
/// Le monde les pose devant le héros selon l'heure et l'endroit ; libre à lui de passer son chemin.
/// </summary>
/// <remarks>
/// Le tirage dépend de la graine et du quart de journée : recharger la partie ne fait pas apparaître autre chose, et à
/// plusieurs l'hôte et l'invité tomberaient d'accord.
/// </remarks>
public static class Encounters
{
    public const int SlotsPerDay = 4;

    /// <summary>Une chance sur deux par quart de journée : assez pour espérer, trop peu pour s'y attendre.</summary>
    public const int Chance = 50;

    /// <summary>Jours avant de revoir la même.</summary>
    public const int RestDays = 6;

    public const int Nearest = 2;
    public const int Farthest = 5;

    public static int SlotOf(int day, double hour) => (day * SlotsPerDay) + (int)(hour * SlotsPerDay / 24);

    /// <summary>Passe au quart de journée suivant. La rencontre laissée en plan s'en va ; une autre l'attend peut-être.</summary>
    /// <param name="state">L'état d'avant.</param>
    /// <param name="seed">Graine du monde.</param>
    /// <param name="day">Jour.</param>
    /// <param name="hour">Heure.</param>
    /// <param name="plans">Toutes les rencontres du jeu.</param>
    /// <param name="hero">Dalle du héros.</param>
    /// <param name="byRoad">Cette dalle borde-t-elle une route ? <c>null</c> : on ne peut rien y poser.</param>
    public static EncounterState Step(EncounterState state, int seed, int day, double hour, IEnumerable<EncounterPlan> plans, HexCoord hero, Func<HexCoord, bool?> byRoad)
    {
        int slot = SlotOf(day, hour);
        if (slot == state.Slot)
        {
            return state;
        }

        EncounterState empty = state with { Slot = slot, Id = null };
        SeededRandom random = Draw.For(seed, "encounter", slot);
        if (random.Next(0, 100) >= Chance)
        {
            return empty;
        }

        List<(HexCoord Cell, bool ByRoad)> cells = HexCoord.Range(hero, Farthest)
            .Where(c => c.DistanceTo(hero) >= Nearest)
            .Select(c => (Cell: c, ByRoad: byRoad(c)))
            .Where(c => c.ByRoad is not null)
            .Select(c => (c.Cell, c.ByRoad!.Value))
            .OrderBy(c => c.Cell.Q).ThenBy(c => c.Cell.R)
            .ToList();
        List<EncounterPlan> fit = plans
            .Where(p => p.FitsHour(hour) && (!state.Met.TryGetValue(p.Id, out int last) || day - last >= RestDays) && cells.Any(c => c.ByRoad == p.ByRoad))
            .OrderBy(p => p.Id, StringComparer.Ordinal)
            .ToList();
        if (fit.Count == 0)
        {
            return empty;
        }

        EncounterPlan plan = fit[random.Next(0, fit.Count)];
        cells = cells.Where(c => c.ByRoad == plan.ByRoad).ToList();
        HexCoord cell = cells[random.Next(0, cells.Count)].Cell;
        return empty with { Id = plan.Id, CellQ = cell.Q, CellR = cell.R };
    }

    /// <summary>Le héros s'est arrêté : cette rencontre ne reviendra pas avant quelques jours.</summary>
    public static EncounterState Close(EncounterState state, int day)
        => state.Id is not { } id ? state : state with { Id = null, Met = new Dictionary<string, int>(state.Met) { [id] = day } };
}
