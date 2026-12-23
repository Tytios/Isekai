using System;
using Isekai.Simulation.Combat;

namespace Isekai.Simulation.Cards;

/// <summary>
/// Aiguise l'arme : chaque coup d'arme fait <paramref name="Amount"/> dégâts de plus jusqu'à la fin
/// du combat. Un fil ne s'affûte pas deux fois : seul le meilleur aiguisage compte.
/// </summary>
public sealed record SharpenEffect(int Amount) : ICardEffect
{
    public void Apply(CombatSession combat, Combatant source, Combatant? target, CardDefinition card) => combat.Sharpen(source, Amount);

    public int Score(CombatSession combat, Combatant source, Combatant? target) => Math.Max(0, Amount - source.Edge) * 2;
}
