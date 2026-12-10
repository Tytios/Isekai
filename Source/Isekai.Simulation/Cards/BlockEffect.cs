using Isekai.Simulation.Combat;

namespace Isekai.Simulation.Cards;

/// <summary>
/// Parade : absorbe des dégâts jusqu'au début du prochain tour du lanceur.
/// </summary>
public sealed record BlockEffect(int Amount) : ICardEffect
{
    public void Apply(CombatSession combat, Combatant source, Combatant? target, CardDefinition card)
        => combat.AddBlock(source, Amount);

    public int Score(CombatSession combat, Combatant source, Combatant? target)
    {
        // Utile seulement si un ennemi peut frapper bientôt (à 2 cases ou moins).
        foreach (Combatant enemy in combat.EnemiesOf(source))
        {
            if (enemy.Position.DistanceTo(source.Position) <= 2)
            {
                return Amount / 2;
            }
        }

        return 0;
    }
}
