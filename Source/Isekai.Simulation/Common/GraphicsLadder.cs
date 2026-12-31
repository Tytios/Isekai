namespace Isekai.Simulation.Common;

/// <summary>Réglages d'image proposés, du plus lourd au plus léger. Aucun nom de carte graphique : on mesure.</summary>
public enum GraphicsRung
{
    /// <summary>Fine, et la lumière rebondit sur le décor.</summary>
    Splendid,
    Fine,
    Balanced,
    Light,

    /// <summary>Légère, calculée plus petite puis agrandie.</summary>
    LightSmaller,

    /// <summary>La même, encore plus petite.</summary>
    LightSmallest,
}

/// <summary>
/// Choix de la finesse au premier lancement (demande de l'auteur, 31/12/2026) : on part de « fine », on mesure, et l'on
/// descend tant que l'image coûte trop cher. Une carte qui a de la marge monte d'un cran.
/// </summary>
public static class GraphicsLadder
{
    /// <summary>Temps d'une image visé (ms). Soixante par seconde en laissent 16,7 : le reste est pour les gros moments.</summary>
    public const double Budget = 11;

    /// <summary>En dessous, à « fine », la lumière globale passe aussi.</summary>
    public const double Spare = 4.5;

    /// <summary>Le prochain réglage à essayer ; <c>null</c> : celui-ci convient.</summary>
    /// <param name="rung">Le réglage mesuré.</param>
    /// <param name="milliseconds">Ce que coûte une image.</param>
    /// <param name="climbed">On vient de monter : si c'est trop, on redescend, et l'on s'arrête là.</param>
    public static GraphicsRung? Next(GraphicsRung rung, double milliseconds, bool climbed = false)
    {
        if (milliseconds <= Budget)
        {
            return rung == GraphicsRung.Fine && !climbed && milliseconds <= Spare ? GraphicsRung.Splendid : null;
        }

        if (rung == GraphicsRung.LightSmallest)
        {
            return null;
        }

        // Très loin du compte : inutile de faire attendre sur le cran d'après.
        int step = milliseconds > Budget * 3 && rung is (GraphicsRung.Fine or GraphicsRung.Balanced) ? 2 : 1;
        return rung + step;
    }
}
