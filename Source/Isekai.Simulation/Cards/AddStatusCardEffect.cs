using Isekai.Simulation.Combat;

namespace Isekai.Simulation.Cards;

/// <summary>
/// Impose une carte de statut à la cible (ex. Crachat du slime, notes de conception §7.3).
/// </summary>
public sealed record AddStatusCardEffect(CardDefinition StatusCard, PileDestination Destination, int Count = 1) : ICardEffect
{
    public void Apply(CombatSession combat, Combatant source, Combatant? target, CardDefinition card)
    {
        if (target is null)
        {
            return;
        }

        for (int i = 0; i < Count; i++)
        {
            combat.AddStatusCard(target, StatusCard, Destination);
        }
    }

    // Inutile d'en remettre une si la cible en a déjà une en main.
    public int Score(CombatSession combat, Combatant source, Combatant? target)
        => target is null || target.Cards.HandContains(StatusCard.Id) ? 0 : 6;
}
