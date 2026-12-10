using Isekai.Simulation.Combat;

namespace Isekai.Simulation.Cards;

/// <summary>
/// Coup préparé : le coup part au début du prochain tour du lanceur, si la cible est encore
/// à portée. La préparation est visible : la cible peut s'éloigner (notes de conception §7.4).
/// </summary>
public sealed record PrepareStrikeEffect(int Amount) : ICardEffect
{
    public void Apply(CombatSession combat, Combatant source, Combatant? target, CardDefinition card)
    {
        if (target is not null)
        {
            combat.PrepareStrike(source, target, Amount, card);
        }
    }

    // Pari sur l'avenir : moins sûr qu'un coup immédiat, donc compté à moitié.
    public int Score(CombatSession combat, Combatant source, Combatant? target)
        => target is null ? 0 : combat.PreviewDamage(source, target, Amount) / 2;
}
