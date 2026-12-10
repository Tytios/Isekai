using Isekai.Simulation.Combat;

namespace Isekai.Simulation.Cards;

/// <summary>Inflige des dégâts à la cible (modifiés par le moral, réduits par la parade).</summary>
public sealed record DamageEffect(int Amount) : ICardEffect
{
    public void Apply(CombatSession combat, Combatant source, Combatant? target, CardDefinition card)
    {
        if (target is not null)
        {
            combat.DealDamage(source, target, Amount);
        }
    }

    public int Score(CombatSession combat, Combatant source, Combatant? target)
    {
        if (target is null)
        {
            return 0;
        }

        // Achever la cible vaut beaucoup plus que des dégâts ordinaires.
        int damage = combat.PreviewDamage(source, target, Amount);
        return damage >= target.Hp ? damage + 20 : damage;
    }
}
