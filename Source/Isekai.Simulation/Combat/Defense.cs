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

    /// <summary>Esquivé : la carte entière part dans le vide, et le défenseur change de case.</summary>
    Dodged,

    /// <summary>Esquive ratée : pris en plein mouvement, il encaisse davantage.</summary>
    DodgeFailed,
}

/// <summary>Fenêtres de temps de la parade, en secondes autour de l'instant de l'impact.</summary>
public sealed record DefenseTuning
{
    /// <summary>Annonce visible avant que l'anneau ne bouge : on sait qu'il va falloir réagir.</summary>
    public double HeraldTime { get; init; } = 0.6;

    /// <summary>Temps que met l'anneau à se resserrer sur le coup le plus vif (voir <see cref="ReactionEase.Lead"/>).</summary>
    public double LeadTime { get; init; } = 0.6;

    /// <summary>Écart toléré pour une parade réussie (avant ou après l'impact).</summary>
    public double ParryWindow { get; init; } = 0.09;

    /// <summary>Écart toléré pour une parade parfaite.</summary>
    public double PerfectWindow { get; init; } = 0.028;

    /// <summary>Écart toléré pour une esquive : plus serré que la parade, plus large que la parade parfaite.</summary>
    public double DodgeWindow { get; init; } = 0.05;

    /// <summary>Les mêmes fenêtres, plus larges (au-dessus de 1) ou plus étroites : c'est la difficulté du geste.</summary>
    public DefenseTuning Eased(double ease) => this with { ParryWindow = ParryWindow * ease, PerfectWindow = PerfectWindow * ease, DodgeWindow = DodgeWindow * ease };
}

/// <summary>
/// Difficulté d'un geste en temps réel. Elle se voit : la bande à viser est plus large quand c'est facile, plus mince
/// quand c'est dur.
/// </summary>
public static class ReactionEase
{
    public const double Hardest = 0.65;
    public const double Easiest = 1.5;

    /// <summary>Parer : un adversaire plus fort frappe plus sec ; un coup lourd se voit venir.</summary>
    /// <param name="levelGap">Niveau de l'attaquant moins celui du défenseur.</param>
    /// <param name="cardCost">PD de la carte qui frappe.</param>
    public static double Parry(int levelGap, int cardCost)
        => Math.Clamp(1.1 - (0.07 * levelGap) + (0.05 * (cardCost - 3)), Hardest, Easiest);

    /// <summary>
    /// Durée du resserrement. Un coup lourd vient lentement, un coup vif surprend, et aucun ne tombe tout à fait au même
    /// rythme que le précédent : on regarde l'anneau, on ne compte pas dans sa tête.
    /// </summary>
    /// <param name="shortest">Durée du coup le plus vif.</param>
    /// <param name="cardCost">PD de la carte qui frappe.</param>
    /// <param name="whim">Part d'imprévu, entre 0 et 1.</param>
    public static double Lead(double shortest, int cardCost, double whim)
        => shortest + (0.05 * Math.Clamp(cardCost - 2, 0, 6)) + (0.25 * Math.Clamp(whim, 0, 1));

    /// <summary>Enchaîner : plus la suite est longue, plus le dernier geste est serré.</summary>
    public static double Combo(int length) => Math.Clamp(1.25 - (0.15 * (length - 2)), Hardest, Easiest);
}

/// <summary>Note un appui selon son écart avec l'impact (logique pure, testable).</summary>
public static class DefenseTiming
{
    /// <summary>
    /// Résultat d'un appui fait <paramref name="offset"/> secondes après l'impact (négatif : avant).
    /// <c>null</c> : aucun appui.
    /// </summary>
    public static DefenseOutcome Grade(double? offset, DefenseTuning tuning)
    {
        if (offset is not { } value)
        {
            return DefenseOutcome.Missed;
        }

        double distance = Math.Abs(value);
        if (distance <= tuning.PerfectWindow)
        {
            return DefenseOutcome.Perfect;
        }

        return distance <= tuning.ParryWindow ? DefenseOutcome.Parried : DefenseOutcome.Missed;
    }

    /// <summary>
    /// Résultat d'une esquive. Pas de demi-réussite : ou bien on n'est plus là, ou bien on est pris en plein mouvement.
    /// </summary>
    public static DefenseOutcome GradeDodge(double offset, DefenseTuning tuning)
        => Math.Abs(offset) <= tuning.DodgeWindow ? DefenseOutcome.Dodged : DefenseOutcome.DodgeFailed;

    /// <summary>
    /// L'appui n'est plus possible : la fenêtre de parade est passée. Un appui trop tôt est aussi
    /// définitif (on ne peut pas marteler la touche).
    /// </summary>
    public static bool IsClosed(double elapsedSinceImpact, DefenseTuning tuning)
        => elapsedSinceImpact > tuning.ParryWindow;
}
