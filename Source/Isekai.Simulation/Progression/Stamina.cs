using System;

namespace Isekai.Simulation.Progression;

/// <summary>
/// Endurance du héros (§7.8) : diminue avec les actions physiques, ne remonte qu'au repos en
/// lieu sûr (ou plus tard avec nourriture et consommables). Traduit le palier atteint en effets
/// concrets que le monde et le combat appliquent.
/// </summary>
public sealed class Stamina
{
    // Cases parcourues en exploration depuis le dernier point d'endurance perdu.
    private double _explorationSteps;

    public Stamina(FatigueRules rules, int? current = null)
    {
        Rules = rules;
        Current = Math.Clamp(current ?? rules.MaxStamina, 0, rules.MaxStamina);
    }

    public FatigueRules Rules { get; }

    public int Current { get; private set; }

    /// <summary>Multiplicateur de la fatigue (entraînement « Souffle long » : moins de 1).</summary>
    public float FatigueMultiplier { get; set; } = 1f;

    /// <summary>Fatigue d'un effort (combat, marche) : réduite par l'entraînement.</summary>
    public FatigueStage Tire(int amount) => Spend((int)MathF.Round(Math.Max(0, amount) * FatigueMultiplier));

    public int Max => Rules.MaxStamina;

    public FatigueStage Stage => Rules.StageFor(Current);

    /// <summary>PD retirés à chaque tour de combat.</summary>
    public int DecisionPointPenalty => Stage >= FatigueStage.Tired ? Rules.TiredDecisionPointPenalty : 0;

    /// <summary>Multiplicateur de la vitesse de marche en exploration.</summary>
    public float WalkSpeedMultiplier => Stage >= FatigueStage.Tired ? Rules.TiredWalkSpeedMultiplier : 1f;

    /// <summary>Cartes Épuisement à ajouter au deck au début du prochain combat.</summary>
    public int ExhaustionCards => Stage >= FatigueStage.Weary ? Rules.WearyExhaustionCards : 0;

    /// <summary>
    /// Le héros peut-il engager un combat de lui-même ? Épuisé, il ne peut plus que se défendre
    /// (ou fuir) si un monstre l'attaque.
    /// </summary>
    public bool CanEngage => Stage != FatigueStage.Exhausted;

    /// <summary>Dépense de l'endurance (sans descendre sous 0). Renvoie le palier atteint.</summary>
    public FatigueStage Spend(int amount)
    {
        Current = Math.Max(0, Current - Math.Max(0, amount));
        return Stage;
    }

    /// <summary>Récupère de l'endurance (nourriture, auberge…), sans dépasser le maximum.</summary>
    public void Recover(int amount) => Current = Math.Min(Max, Current + Math.Max(0, amount));

    /// <summary>Repos au campement : remonte jusqu'au plafond du campement, jamais plus bas qu'avant.</summary>
    public void RestAtCamp() => Current = Math.Max(Current, Math.Min(Max, Rules.CampRestStamina));

    /// <summary>Repos complet (auberge, lieu sûr d'une ville ou d'un village).</summary>
    public void RestFully() => Current = Max;

    /// <summary>
    /// Compte une case parcourue en exploration. Toutes les
    /// <see cref="FatigueRules.ExplorationStepsPerPoint"/> cases, l'endurance baisse de 1.
    /// </summary>
    /// <param name="effort">Ce que coûte ce pas (1 : comme d'habitude ; davantage dans le froid).</param>
    /// <returns>Vrai si l'endurance a baissé.</returns>
    public bool WalkStep(double effort = 1)
    {
        _explorationSteps += effort;
        // L'entraînement allonge la marche avant chaque point de fatigue.
        if (_explorationSteps < Math.Max(1, (int)MathF.Round(Rules.ExplorationStepsPerPoint / Math.Max(0.1f, FatigueMultiplier))))
        {
            return false;
        }

        _explorationSteps = 0;
        Spend(1);
        return true;
    }
}
