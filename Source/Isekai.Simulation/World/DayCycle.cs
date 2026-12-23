using System;
using System.Collections.Generic;

namespace Isekai.Simulation.World;

/// <summary>
/// Cycle jour-nuit : dit entre quelles étapes de la journée on se trouve. Les ambiances elles-mêmes
/// (couleurs, brume, lampes) sont des données ; ici, seulement le calcul de l'heure.
/// </summary>
public static class DayCycle
{
    /// <summary>
    /// Étapes qui encadrent une heure, et l'avancement (0 à 1) de l'une à l'autre. La journée est
    /// une boucle : après la dernière étape du soir vient la première du lendemain.
    /// </summary>
    /// <param name="hours">Heures des étapes (0 à 24), dans l'ordre croissant.</param>
    /// <param name="hour">Heure du monde (0 à 24).</param>
    public static (int From, int To, float Blend) Locate(IReadOnlyList<float> hours, double hour)
    {
        if (hours.Count == 0)
        {
            throw new ArgumentException("Il faut au moins une étape.", nameof(hours));
        }

        int to = 0;
        while (to < hours.Count && hours[to] <= hour)
        {
            to++;
        }

        int from = (to + hours.Count - 1) % hours.Count;
        to %= hours.Count;
        double span = hours[to] - hours[from];
        double done = hour - hours[from];
        span += span <= 0 ? 24 : 0;
        done += done < 0 ? 24 : 0;
        return (from, to, (float)Math.Clamp(done / span, 0, 1));
    }

    /// <summary>
    /// Course de l'astre qui éclaire : le soleil de 6 h à 20 h, puis la lune. De 0 (il se lève) à 1
    /// (il se couche), et vrai s'il s'agit du soleil.
    /// </summary>
    public static (float Progress, bool Sun) Course(double hour)
        => hour is >= 6 and < 20
            ? ((float)((hour - 6) / 14), true)
            : ((float)((hour >= 20 ? hour - 20 : hour + 4) / 10), false);
}
