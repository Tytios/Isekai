using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;

namespace Isekai.Simulation.World;

/// <summary>Où en est la piste d'une grande bête (sauvegardé tel quel).</summary>
/// <param name="Step">Traces déjà lues.</param>
/// <param name="Slain">Combien de fois on en est venu à bout.</param>
/// <param name="BackOn">Jour à partir duquel une autre prend sa place.</param>
/// <param name="Best">La bête qui te bat : la plus grande part de sa vie qu'on lui ait prise en un combat, en pour cent.</param>
public sealed record GreatBeastState(int Step = 0, int Slain = 0, int BackOn = 0, int Best = 0);

/// <summary>
/// Les grandes bêtes rares (§9.4), une par région. Personne ne les désigne : on tombe sur une trace, qui mène à une autre,
/// puis à l'endroit où elle se tient. La piste dépend de la graine : elle est la même pour tous, et pour toujours, jusqu'à ce
/// que la bête tombe.
/// </summary>
public static class GreatBeasts
{
    /// <summary>Traces à lire avant de la trouver.</summary>
    public const int Traces = 2;

    /// <summary>Jours avant qu'une autre s'installe : assez pour l'oublier, pas assez pour s'en passer.</summary>
    public const int RestDays = 14;

    public const int FirstTrace = 6;
    public const int NearestDen = 10;
    public const int FarthestDen = 13;

    /// <summary>Est-elle dans le pays aujourd'hui ?</summary>
    public static bool IsAbout(GreatBeastState state, int day) => day >= state.BackOn;

    /// <summary>La trace qu'on vient de lire mène à la suivante, ou à elle.</summary>
    public static GreatBeastState Read(GreatBeastState state) => state with { Step = Math.Min(Traces, state.Step + 1) };

    public static GreatBeastState Fall(GreatBeastState state, int day) => new(0, state.Slain + 1, day + RestDays);

    public const int NearestHaunt = 5;
    public const int FarthestHaunt = 9;

    /// <summary>
    /// La bête qui te bat (§9.5) rôde autour du village de départ : où se tient-elle aujourd'hui ? Elle change de coin chaque
    /// jour, et après chaque rencontre.
    /// </summary>
    /// <returns><c>null</c> si le pays n'a pas la place.</returns>
    public static HexCoord? Haunt(HexCoord village, int day, int meetings, Func<HexCoord, bool> isFree, int seed)
    {
        List<HexCoord> free = HexCoord.Range(village, FarthestHaunt).Where(c => c.DistanceTo(village) >= NearestHaunt && isFree(c) && c.Neighbors().Count(isFree) >= 3)
            .OrderBy(c => c.Q).ThenBy(c => c.R).ToList();
        return free.Count == 0 ? null : free[Draw.For(seed, "rival", day, meetings).Next(0, free.Count)];
    }

    /// <summary>Un combat perdu ou fui contre elle : on retient jusqu'où on est allé, et elle va rôder ailleurs.</summary>
    /// <param name="state">Où on en était.</param>
    /// <param name="taken">Part de sa vie qu'on lui a prise, en pour cent.</param>
    public static GreatBeastState Meet(GreatBeastState state, int taken) => state with { Step = state.Step + 1, Best = Math.Max(state.Best, taken) };

    /// <summary>Les traces, puis son repaire. Vide si le pays n'a pas la place.</summary>
    /// <param name="village">Dalle centrale du village de sa région.</param>
    /// <param name="id">Espèce.</param>
    /// <param name="slain">Combien sont tombées avant elle : la suivante s'installe ailleurs.</param>
    /// <param name="isFree">Peut-on y poser quelque chose ?</param>
    /// <param name="seed">Graine du monde.</param>
    public static IReadOnlyList<HexCoord> Trail(HexCoord village, string id, int slain, Func<HexCoord, bool> isFree, int seed)
    {
        List<HexCoord> free = HexCoord.Range(village, FarthestDen).Where(c => c.DistanceTo(village) >= FirstTrace && isFree(c)).OrderBy(c => c.Q).ThenBy(c => c.R).ToList();
        // Son repaire est à l'air libre : on ne la surprend pas au fond d'une impasse entre deux étangs.
        List<HexCoord> dens = free.Where(c => c.DistanceTo(village) >= NearestDen && c.Neighbors().Count(isFree) >= 3).ToList();
        if (dens.Count == 0)
        {
            return Array.Empty<HexCoord>();
        }

        HexCoord den = dens[Draw.For(seed, "great-" + id, slain).Next(0, dens.Count)];
        var trail = new List<HexCoord>();
        for (int i = 0; i < Traces; i++)
        {
            // Des étapes régulières, du village vers elle.
            int far = FirstTrace + (i * (den.DistanceTo(village) - FirstTrace) / Traces);
            List<HexCoord> open = free.Where(c => c.DistanceTo(den) >= 2 && !trail.Contains(c)).ToList();
            if (open.Count == 0)
            {
                return Array.Empty<HexCoord>();
            }

            trail.Add(open.OrderBy(c => (Math.Abs(c.DistanceTo(village) - far) * 2) + c.DistanceTo(den)).ThenBy(c => c.Q).ThenBy(c => c.R).First());
        }

        trail.Add(den);
        return trail;
    }
}
