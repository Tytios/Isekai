using System;
using Isekai.Simulation.Combat;

namespace Isekai.Simulation.Progression;

/// <summary>Palier de fatigue (notes de conception §7.8), du plus reposé au plus épuisé.</summary>
public enum FatigueStage
{
    /// <summary>Fatigue légère : aucun effet.</summary>
    Rested,

    /// <summary>Fatigue moyenne : PD réduits, marche plus lente.</summary>
    Tired,

    /// <summary>Fatigue forte : des cartes Épuisement s'ajoutent au deck à chaque combat.</summary>
    Weary,

    /// <summary>Épuisement total : impossible d'engager un combat volontairement.</summary>
    Exhausted,
}

/// <summary>
/// Réglages de la fatigue (§7.8). En jeu, lus depuis <c>Data/fatigue_rules.tres</c>.
/// </summary>
/// <remarks>
/// La fatigue est une barre d'<b>endurance</b> qui descend : à <see cref="MaxStamina"/> le héros
/// est frais, à 0 il est épuisé. Les paliers sont des seuils sur cette barre.
/// </remarks>
public sealed record FatigueRules
{
    public int MaxStamina { get; init; } = 100;

    /// <summary>En dessous de ce seuil : fatigue moyenne.</summary>
    public int TiredBelow { get; init; } = 60;

    /// <summary>En dessous de ce seuil : fatigue forte.</summary>
    public int WearyBelow { get; init; } = 30;

    /// <summary>Coût fixe d'un combat (tension, garde levée), quelle que soit sa durée.</summary>
    public int CombatCost { get; init; } = 3;

    /// <summary>Coût de chaque carte jouée par le héros.</summary>
    public int CardPlayedCost { get; init; } = 2;

    /// <summary>Pas de déplacement en combat pour 1 point d'endurance.</summary>
    public int CombatStepsPerPoint { get; init; } = 2;

    /// <summary>Coût supplémentaire d'une fuite réussie.</summary>
    public int FleeCost { get; init; } = 8;

    /// <summary>Cases parcourues en exploration pour 1 point d'endurance (les longs trajets fatiguent).</summary>
    public int ExplorationStepsPerPoint { get; init; } = 8;

    /// <summary>PD retirés à chaque tour de combat à partir de la fatigue moyenne.</summary>
    public int TiredDecisionPointPenalty { get; init; } = 2;

    /// <summary>Vitesse de marche en exploration à partir de la fatigue moyenne (0,75 = 25 % plus lent).</summary>
    public float TiredWalkSpeedMultiplier { get; init; } = 0.75f;

    /// <summary>Cartes Épuisement ajoutées au deck au début de chaque combat en fatigue forte.</summary>
    public int WearyExhaustionCards { get; init; } = 2;

    /// <summary>
    /// Endurance rendue par le repos au campement : il remonte la barre jusqu'à ce niveau, sans
    /// aller au-delà (le campement récupère moins bien que l'auberge, §7.8).
    /// </summary>
    public int CampRestStamina { get; init; } = 80;

    /// <summary>Palier correspondant à une endurance donnée.</summary>
    public FatigueStage StageFor(int stamina)
        => stamina <= 0 ? FatigueStage.Exhausted
            : stamina < WearyBelow ? FatigueStage.Weary
            : stamina < TiredBelow ? FatigueStage.Tired
            : FatigueStage.Rested;

    /// <summary>
    /// Endurance dépensée par le héros pendant un combat : coût fixe, cartes jouées (statuts
    /// compris : s'en débarrasser est aussi un effort), pas faits, et fuite.
    /// </summary>
    public int CombatFatigue(CombatSession session, Combatant hero)
    {
        int cards = 0;
        foreach (CardUse use in session.CardUses)
        {
            if (use.Source == hero)
            {
                cards++;
            }
        }

        int steps = (hero.StepsMoved + CombatStepsPerPoint - 1) / Math.Max(1, CombatStepsPerPoint);
        int flee = hero.HasFled ? FleeCost : 0;
        return CombatCost + cards * CardPlayedCost + steps + flee;
    }
}
