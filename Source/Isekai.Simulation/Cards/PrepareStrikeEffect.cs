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

    /// <summary>
    /// Pari sur l'avenir : moins sûr qu'un coup immédiat, donc compté à moitié. Presque plein contre une proie coincée ;
    /// de moins en moins contre qui s'est déjà écarté : à force de frapper dans le vide, on change d'idée.
    /// </summary>
    public int Score(CombatSession combat, Combatant source, Combatant? target)
    {
        if (target is null)
        {
            return 0;
        }

        int damage = combat.PreviewDamage(source, target, Amount);
        // Les prudents reculent dès qu'ils voient le geste : autant ne pas leur en laisser le temps.
        bool wary = target.Ai is { Instinct: true } or { KeepsDistance: true } or { WaryOfPreparedStrikes: true };
        return combat.IsCornered(target) ? damage * 9 / 10 : damage / (2 << System.Math.Min(3, source.Whiffs + (wary ? 1 : 0)));
    }
}
