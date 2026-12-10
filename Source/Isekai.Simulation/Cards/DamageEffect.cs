using Isekai.Simulation.Combat;

namespace Isekai.Simulation.Cards;

/// <summary>
/// Inflige des dégâts à la cible (modifiés par le moral). La parade les réduit, sauf si
/// <paramref name="IgnoresBlock"/> (ex. Estoc perforant).
/// </summary>
public sealed record DamageEffect(int Amount, bool IgnoresBlock = false) : ICardEffect
{
    public void Apply(CombatSession combat, Combatant source, Combatant? target, CardDefinition card)
    {
        if (target is not null)
        {
            combat.DealDamage(source, target, Amount, IgnoresBlock);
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
        int expected = IgnoresBlock ? damage : System.Math.Max(0, damage - target.Block);
        return expected >= target.Hp ? expected + 20 : expected;
    }
}
