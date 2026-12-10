using Isekai.Simulation.Cards;

namespace Isekai.Simulation.Combat;

/// <summary>Coup préparé en attente (voir <see cref="PrepareStrikeEffect"/>).</summary>
public sealed record PreparedStrike(Combatant Target, int Amount, CardDefinition Card, CardUse? Use = null);
