using Isekai.Simulation.Combat;

namespace Isekai.Simulation.Cards;

/// <summary>
/// Un effet élémentaire de carte (dégâts, parade, statut…). Une carte en enchaîne plusieurs.
/// </summary>
public interface ICardEffect
{
    /// <summary>Applique l'effet. <paramref name="target"/> est <c>null</c> pour une carte sans cible.</summary>
    void Apply(CombatSession combat, Combatant source, Combatant? target, CardDefinition card);

    /// <summary>
    /// Intérêt de l'effet pour l'IA dans cette situation (0 = inutile). Sert au score
    /// « utility AI » des monstres (notes de conception §9).
    /// </summary>
    int Score(CombatSession combat, Combatant source, Combatant? target);
}
