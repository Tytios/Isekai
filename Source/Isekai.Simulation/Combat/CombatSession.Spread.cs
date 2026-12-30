using System;
using System.Linq;
using Isekai.Simulation.Cards;

namespace Isekai.Simulation.Combat;

// La fourchette des dégâts, les coups dans le vide, et l'aperçu qui ne vend pas la mèche.
public sealed partial class CombatSession
{
    /// <summary>
    /// Aperçu d'un tour en préparation : personne n'y tombe. Avec des dégâts tirés au sort, on ne sait pas d'avance
    /// qui sera debout ; et c'est au joueur de compter ses coups (choix de l'auteur, 30/12/2026).
    /// </summary>
    public bool NobodyFalls { get; private init; }

    private int LifeAfter(Combatant target, int damage) => Math.Max(NobodyFalls ? Math.Min(1, target.Hp) : 0, target.Hp - damage);

    /// <summary>Le sort tranche dans la fourchette de la carte. Un aperçu, lui, garde la moyenne.</summary>
    private int Rolled(Combatant target, int damage, CardDefinition? card)
    {
        if (IsPreview || card is not { Spread: > 0 })
        {
            return damage;
        }

        (int low, int high) = DamageSpread.Around(damage, card.Spread);
        return low == high ? damage : Shelled(target, _random.Next(low, high + 1));
    }

    /// <summary>Le moins et le plus que cette carte peut enlever à cette cible, avant sa parade et hors coup critique.</summary>
    public (int Low, int High) DamageRange(Combatant source, Combatant target, CardDefinition card)
    {
        int low = 0, high = 0;
        foreach (ICardEffect effect in card.Effects)
        {
            (int amount, int hits) = effect switch
            {
                DamageEffect d => (d.Amount, d.Hits),
                AreaDamageEffect a => (a.Amount, 1),
                PrepareStrikeEffect p => (p.Amount, 1),
                ChargeEffect c => (c.Amount + (c.BonusPerCell * ChargePath(source.Position, target).Count), 1),
                BulwarkEffect b => (b.Amount + Math.Min(b.Cap, source.Block), 1),
                _ => (0, 0),
            };
            if (hits > 0)
            {
                (int Low, int High) one = DamageSpread.Around(PreviewDamage(source, target, amount, card), card.Spread);
                low += one.Low * hits;
                high += one.High * hits;
            }
        }

        return (low, high);
    }

    /// <summary>
    /// La cible est tombée entre-temps : la carte part quand même, dans le vide. Elle coûte ce qu'elle coûte.
    /// </summary>
    private bool Waste(Combatant combatant, CardInstance card, Combatant gone, int cost)
    {
        combatant.DecisionPoints -= cost;
        combatant.SpendMana(card.Definition.ManaCost);
        combatant.Cards.RemovePlayed(card);
        combatant.PendingCombo = null;
        Events.Publish(new CardWastedEvent(combatant, card.Definition, gone));
        if (card.Definition.EndsTurn)
        {
            EndTurn(combatant);
        }

        return true;
    }
}
