using System;

namespace Isekai.Simulation.World;

/// <summary>
/// Rattrapage au chargement (§12) : en solo, le monde ne tourne que quand le jeu est lancé. Au
/// retour du joueur, on avance l'horloge du monde du temps réellement écoulé depuis la
/// sauvegarde, avec un plafond : les repaires se repeuplent, les quêtes reviennent au tableau.
/// </summary>
public static class WorldCatchUp
{
    /// <summary>Plafond du rattrapage : au-delà, le monde est simplement « reposé ».</summary>
    public static readonly TimeSpan MaxCatchUp = TimeSpan.FromHours(1);

    /// <summary>
    /// Secondes de monde à rattraper entre la sauvegarde et maintenant (0 si l'horloge recule ou
    /// si la sauvegarde n'a pas de date).
    /// </summary>
    public static double Seconds(DateTime savedAtUtc, DateTime nowUtc)
    {
        if (savedAtUtc == default || nowUtc <= savedAtUtc)
        {
            return 0;
        }

        TimeSpan elapsed = nowUtc - savedAtUtc;
        return Math.Min(elapsed.TotalSeconds, MaxCatchUp.TotalSeconds);
    }
}
