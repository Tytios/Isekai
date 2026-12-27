using System.Linq;
using Isekai.Simulation.Combat;

namespace Isekai.Simulation.Cards;

/// <summary>
/// Foudre : si la cible touche de l'eau, le courant y court et blesse tous ceux qui touchent la même, alliés compris
/// (voir <see cref="CombatSession.Conducted"/>).
/// </summary>
public sealed record CurrentEffect(int Amount) : ICardEffect
{
    public void Apply(CombatSession combat, Combatant source, Combatant? target, CardDefinition card)
    {
        if (target is not null)
        {
            combat.Electrify(source, target, Amount);
        }
    }

    public int Score(CombatSession combat, Combatant source, Combatant? target)
        => target is null ? 0 : combat.Conducted(source, target).Sum(c => c.Team == source.Team ? -Amount : Amount);
}
