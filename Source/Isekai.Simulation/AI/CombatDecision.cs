using Isekai.Simulation.Cards;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Hex;

namespace Isekai.Simulation.AI;

/// <summary>Type d'action choisi par l'IA.</summary>
public enum CombatDecisionKind
{
    Move,
    PlayCard,
    Flee,
    EndTurn,

    /// <summary>Sortir l'arme de son dos.</summary>
    SwapWeapon,
}

/// <summary>Une action décidée par l'IA, à exécuter sur la <see cref="CombatSession"/>.</summary>
public sealed record CombatDecision(CombatDecisionKind Kind, HexCoord Destination = default, CardInstance? Card = null, Combatant? Target = null)
{
    public static readonly CombatDecision End = new(CombatDecisionKind.EndTurn);

    public static CombatDecision MoveTo(HexCoord destination) => new(CombatDecisionKind.Move, destination);

    public static CombatDecision Play(CardInstance card, Combatant? target) => new(CombatDecisionKind.PlayCard, Card: card, Target: target);

    public static readonly CombatDecision Swap = new(CombatDecisionKind.SwapWeapon);

    public static readonly CombatDecision Flee = new(CombatDecisionKind.Flee);
}
