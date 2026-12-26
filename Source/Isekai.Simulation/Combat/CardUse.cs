using Isekai.Simulation.Cards;

namespace Isekai.Simulation.Combat;

/// <summary>
/// Une carte jouée pendant le combat : sert à calculer l'XP des cartes (utilisation, coup de grâce).
/// </summary>
public sealed class CardUse
{
    public CardUse(Combatant source, CardDefinition card, Combatant? target)
    {
        Source = source;
        Card = card;
        Target = target;
    }

    public Combatant Source { get; }

    public CardDefinition Card { get; }

    public Combatant? Target { get; }

    /// <summary>Cette carte a achevé un adversaire (directement ou par son coup préparé).</summary>
    public bool Killed { get; internal set; }

    /// <summary>Jouée avec l'arme qui était dans le dos au début du combat (sert à l'usure).</summary>
    public bool FromReserve { get; init; }

    /// <summary>Jouée d'en haut sur une cible en contrebas (sert aux évolutions conditionnelles, §7.2).</summary>
    public bool FromAbove { get; init; }
}
