using System.Linq;
using Isekai.Simulation.Combat;

namespace Isekai.Simulation.Cards;

/// <summary>
/// Lance en arrêt : le premier ennemi qui s'approche à portée de pointe reçoit le coup et s'arrête net, même lancé en
/// pleine charge. Qui était déjà au contact ne craint rien : c'est tout l'art de la lance que de ne pas l'y laisser venir.
/// </summary>
public sealed record BraceEffect(int Amount) : ICardEffect
{
    public void Apply(CombatSession combat, Combatant source, Combatant? target, CardDefinition card) => combat.RaiseBrace(source, Amount, card);

    /// <summary>Utile seulement si quelqu'un doit encore faire un pas pour frapper.</summary>
    public int Score(CombatSession combat, Combatant source, Combatant? target)
        => source.Brace is null && combat.EnemiesOf(source).Any(e => e.Position.DistanceTo(source.Position) is >= 2 and <= 5) ? Amount / 2 : 0;
}
