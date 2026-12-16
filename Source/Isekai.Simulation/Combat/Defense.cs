using System;

namespace Isekai.Simulation.Combat;

/// <summary>Résultat d'une réaction défensive en temps réel (notes de conception §7.11).</summary>
public enum DefenseOutcome
{
    /// <summary>Pas de réaction (attaque non parable, ou personne pour réagir).</summary>
    None,

    /// <summary>Raté : dégâts normaux, sans autre punition.</summary>
    Missed,

    /// <summary>Réussi : dégâts réduits.</summary>
    Parried,

    /// <summary>Parfait : dégâts annulés, et petite contre-attaque.</summary>
    Perfect,
}

/// <summary>Fenêtres de temps de la parade, en secondes autour de l'instant de l'impact.</summary>
public sealed record DefenseTuning
{
    /// <summary>Temps entre l'annonce de l'attaque et l'impact (l'anneau se resserre pendant ce temps).</summary>
    public double LeadTime { get; init; } = 0.8;

    /// <summary>Écart toléré pour une parade réussie (avant ou après l'impact).</summary>
    public double ParryWindow { get; init; } = 0.15;

    /// <summary>Écart toléré pour une parade parfaite.</summary>
    public double PerfectWindow { get; init; } = 0.05;

    /// <summary>Option d'accessibilité « fenêtres larges » : multiplie les deux fenêtres.</summary>
    public double WideMultiplier { get; init; } = 2;
}

/// <summary>Note un appui selon son écart avec l'impact (logique pure, testable).</summary>
public static class DefenseTiming
{
    /// <summary>
    /// Résultat d'un appui fait <paramref name="offset"/> secondes après l'impact (négatif : avant).
    /// <c>null</c> : aucun appui.
    /// </summary>
    public static DefenseOutcome Grade(double? offset, DefenseTuning tuning, bool wide = false)
    {
        if (offset is not { } value)
        {
            return DefenseOutcome.Missed;
        }

        double scale = wide ? tuning.WideMultiplier : 1;
        double distance = Math.Abs(value);
        if (distance <= tuning.PerfectWindow * scale)
        {
            return DefenseOutcome.Perfect;
        }

        return distance <= tuning.ParryWindow * scale ? DefenseOutcome.Parried : DefenseOutcome.Missed;
    }

    /// <summary>
    /// L'appui n'est plus possible : la fenêtre de parade est passée. Un appui trop tôt est aussi
    /// définitif (on ne peut pas marteler la touche).
    /// </summary>
    public static bool IsClosed(double elapsedSinceImpact, DefenseTuning tuning, bool wide = false)
        => elapsedSinceImpact > tuning.ParryWindow * (wide ? tuning.WideMultiplier : 1);
}
