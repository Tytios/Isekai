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

    /// <summary>Points de parade usés qui valent, pour l'IA, un point de dégâts.</summary>
    internal const int BlockWear = 3;

    /// <summary>Intérêt de ces dégâts pour l'IA : achever la cible vaut beaucoup plus que la blesser.</summary>
    internal static int Worth(int damage, Combatant target, bool ignoresBlock)
    {
        int expected = ignoresBlock ? damage : System.Math.Max(0, damage - target.Block);
        if (expected >= target.Hp)
        {
            return expected + 20;
        }

        // Un coup absorbé n'est pas perdu : il use la parade, et le suivant (le sien ou celui d'un allié) passera.
        // Il vaut nettement moins qu'une blessure : à choisir, on frappe celui qui ne se protège pas.
        int absorbed = damage - expected;
        return expected + ((absorbed + BlockWear - 1) / BlockWear);
    }
}
