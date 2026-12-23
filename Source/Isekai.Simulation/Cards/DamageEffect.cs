using Isekai.Simulation.Combat;

namespace Isekai.Simulation.Cards;

/// <summary>
/// Inflige des dégâts à la cible (modifiés par le moral). La parade les réduit, sauf si
/// <paramref name="IgnoresBlock"/> (ex. Estoc perforant). <paramref name="Hits"/> coups de suite :
/// chacun compte à part pour la parade, la puissance et la chance de coup critique.
/// </summary>
public sealed record DamageEffect(int Amount, bool IgnoresBlock = false, int Hits = 1) : ICardEffect
{
    public void Apply(CombatSession combat, Combatant source, Combatant? target, CardDefinition card)
    {
        for (int hit = 0; hit < Hits && target is { IsActive: true } && source.IsActive && !combat.IsOver; hit++)
        {
            combat.DealDamage(source, target, Amount, IgnoresBlock, card);
        }
    }

    public int Score(CombatSession combat, Combatant source, Combatant? target)
    {
        if (target is null)
        {
            return 0;
        }

        return Worth(combat.PreviewDamage(source, target, Amount) * Hits, target, IgnoresBlock);
    }

    /// <summary>Intérêt de ces dégâts pour l'IA : achever la cible vaut beaucoup plus que la blesser.</summary>
    internal static int Worth(int damage, Combatant target, bool ignoresBlock)
    {
        int expected = ignoresBlock ? damage : System.Math.Max(0, damage - target.Block);
        return expected >= target.Hp ? expected + 20 : expected;
    }
}
