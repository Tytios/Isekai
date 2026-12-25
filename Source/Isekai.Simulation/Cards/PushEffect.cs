using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Combat;

namespace Isekai.Simulation.Cards;

/// <summary>
/// Repousse la cible, tout droit. Sans cible (secousse), repousse chaque ennemi à
/// <paramref name="Radius"/> cases ou moins. Le décor fait le reste : voir <see cref="CombatSession.Push"/>.
/// </summary>
public sealed record PushEffect(int Distance = 1, int Radius = 1) : ICardEffect
{
    public void Apply(CombatSession combat, Combatant source, Combatant? target, CardDefinition card)
    {
        // Une charge arrêtée en route n'a personne à repousser.
        if (target is not null && target.Position.DistanceTo(source.Position) > 1 && card.Effects.OfType<ChargeEffect>().Any())
        {
            return;
        }

        // Les plus éloignés d'abord : ils libèrent la place à ceux qui sont devant.
        foreach (Combatant victim in Victims(combat, source, target).OrderByDescending(v => v.Position.DistanceTo(source.Position)).ThenBy(v => v.Id).ToList())
        {
            if (combat.IsOver || !source.IsActive)
            {
                return;
            }

            combat.Push(source, victim, Distance);
        }
    }

    public int Score(CombatSession combat, Combatant source, Combatant? target)
    {
        int score = 0;
        foreach (Combatant victim in Victims(combat, source, target))
        {
            PushForecast push = combat.ForecastPush(source.Position, victim, Distance);
            score += push.Damage;
            // Percuter un ennemi de plus : tant mieux ; un allié : tant pis.
            score += push.Struck is { } struck ? (struck.Team == source.Team ? -1 : 1) * combat.ShockDamage(struck) : 0;
        }

        return score;
    }

    private IEnumerable<Combatant> Victims(CombatSession combat, Combatant source, Combatant? target)
        => target is not null
            ? target.IsActive ? new[] { target } : Enumerable.Empty<Combatant>()
            : combat.EnemiesOf(source).Where(e => e.Position.DistanceTo(source.Position) <= Radius);
}
