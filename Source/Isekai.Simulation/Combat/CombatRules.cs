using System;

namespace Isekai.Simulation.Combat;

/// <summary>
/// Constantes d'équilibrage du combat. Les valeurs par défaut sont celles des notes de
/// conception ; en jeu, elles sont lues depuis <c>Data/combat_rules.tres</c>.
/// </summary>
public sealed record CombatRules
{
    /// <summary>Taille de la main (§7.1).</summary>
    public int HandSize { get; init; } = 6;

    /// <summary>Cases parcourues pour 1 PD (§7.4 : 1 PD pour 2 cases).</summary>
    public int StepsPerDecisionPoint { get; init; } = 2;

    /// <summary>Effet du moral par niveau d'écart (0,05 = 5 % par niveau).</summary>
    public float MoralePerLevel { get; init; } = 0.05f;

    /// <summary>Plafond du moral, en positif comme en négatif (§7.9 : environ ±30 %).</summary>
    public float MoraleCap { get; init; } = 0.3f;

    /// <summary>Durée de la phase de préparation (choix de la case de départ), en secondes.</summary>
    public double PreparationSeconds { get; init; } = 30;

    /// <summary>Temps apporté par chaque tour du joueur (sablier), en secondes.</summary>
    public double TurnSeconds { get; init; } = 30;

    /// <summary>Temps maximal d'un tour, report des secondes non utilisées compris.</summary>
    public double MaxTurnSeconds { get; init; } = 60;

    /// <summary>
    /// Modificateur de moral d'un combattant de niveau <paramref name="ownLevel"/> face à un
    /// adversaire de niveau <paramref name="opponentLevel"/>, plafonné.
    /// </summary>
    public float Morale(int ownLevel, int opponentLevel)
        => Math.Clamp((ownLevel - opponentLevel) * MoralePerLevel, -MoraleCap, MoraleCap);
}
