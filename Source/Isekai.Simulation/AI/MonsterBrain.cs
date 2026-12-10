using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Hex;

namespace Isekai.Simulation.AI;

/// <summary>
/// IA de combat des monstres, de type « utility AI » : chaque action possible reçoit un score
/// selon la situation, et la meilleure est choisie (notes de conception §9).
/// </summary>
/// <remarks>
/// <para>
/// L'IA décide <b>une action à la fois</b> (<see cref="Decide"/>) : l'affichage peut ainsi
/// animer chaque déplacement ou attaque avant de redemander la suite. <see cref="PlayTurn"/>
/// enchaîne tout le tour d'un coup (serveur, tests).
/// </para>
/// <para>
/// Priorités, dans l'ordre :
/// 1. blessé selon son profil → fuir (rejoindre une sortie, sinon s'éloigner) ;
/// 2. visé par un coup préparé → sortir de sa portée (la préparation est visible) ;
/// 3. une carte utile est jouable tout de suite → la meilleure ;
/// 4. une carte deviendrait jouable après un déplacement → s'approcher juste assez ;
/// 5. sinon se rapprocher de l'ennemi le plus proche, ou finir le tour.
/// L'IA n'utilise que les règles publiques de la session : elle ne triche pas.
/// </para>
/// </remarks>
public static class MonsterBrain
{
    /// <summary>Garde-fou : nombre maximal d'actions par tour.</summary>
    public const int MaxActionsPerTurn = 12;

    /// <summary>Choisit la prochaine action du monstre dont c'est le tour.</summary>
    public static CombatDecision Decide(CombatSession combat, Combatant self)
    {
        if (combat.IsOver || combat.Current != self)
        {
            return CombatDecision.End;
        }

        Combatant? nearest = combat.EnemiesOf(self).OrderBy(e => e.Position.DistanceTo(self.Position)).FirstOrDefault();
        if (nearest is null)
        {
            return CombatDecision.End;
        }

        Dictionary<HexCoord, int> reachable = combat.ReachableCells(self);

        if (WantsToFlee(self) && DecideFlight(combat, self, reachable) is { } flight)
        {
            return flight;
        }

        if (DecideDodge(combat, self, reachable) is { } dodge)
        {
            return dodge;
        }

        if (BestPlayableCard(combat, self) is { } play)
        {
            return play;
        }

        if (DecideApproachForCard(combat, self, reachable) is { } approach)
        {
            return approach;
        }

        // Se rapprocher, sans gaspiller de pas si ça ne rapproche pas.
        int currentDistance = self.Position.DistanceTo(nearest.Position);
        HexCoord? closer = reachable.Keys
            .Where(c => c.DistanceTo(nearest.Position) < currentDistance)
            .OrderBy(c => c.DistanceTo(nearest.Position))
            .ThenBy(c => reachable[c])
            .Cast<HexCoord?>()
            .FirstOrDefault();

        return closer is { } cell ? CombatDecision.MoveTo(cell) : CombatDecision.End;
    }

    /// <summary>Exécute une décision. Renvoie <c>false</c> si elle était illégale.</summary>
    public static bool Execute(CombatSession combat, Combatant self, CombatDecision decision) => decision.Kind switch
    {
        CombatDecisionKind.Move => combat.TryMove(self, decision.Destination),
        CombatDecisionKind.PlayCard => decision.Card is not null && combat.TryPlayCard(self, decision.Card, decision.Target),
        CombatDecisionKind.Flee => combat.TryFlee(self),
        _ => combat.EndTurn(self),
    };

    /// <summary>Joue tout le tour du monstre (sans animation).</summary>
    public static void PlayTurn(CombatSession combat, Combatant self)
    {
        for (int i = 0; i < MaxActionsPerTurn && combat.Current == self && !combat.IsOver; i++)
        {
            CombatDecision decision = Decide(combat, self);
            if (!Execute(combat, self, decision) || decision.Kind is CombatDecisionKind.EndTurn or CombatDecisionKind.Flee)
            {
                break;
            }
        }

        // Si le tour n'est pas fini (garde-fou ou action refusée), on le termine proprement.
        if (combat.Current == self && !combat.IsOver)
        {
            combat.EndTurn(self);
        }
    }

    private static bool WantsToFlee(Combatant self)
        => self.Ai is { FleeHealthRatio: > 0f } profile && self.Hp <= self.MaxHp * profile.FleeHealthRatio;

    private static CombatDecision? DecideFlight(CombatSession combat, Combatant self, Dictionary<HexCoord, int> reachable)
    {
        if (combat.ExitCells.Contains(self.Position))
        {
            return CombatDecision.Flee;
        }

        HexCoord? exit = reachable.Keys.Where(combat.ExitCells.Contains).OrderBy(c => reachable[c]).Cast<HexCoord?>().FirstOrDefault();
        if (exit is { } exitCell)
        {
            return CombatDecision.MoveTo(exitCell);
        }

        // Aucune sortie à portée : s'éloigner le plus possible de l'ennemi le plus proche.
        int DistanceToEnemies(HexCoord cell) => combat.EnemiesOf(self).Min(e => e.Position.DistanceTo(cell));
        int current = DistanceToEnemies(self.Position);
        HexCoord best = reachable.Keys.OrderByDescending(DistanceToEnemies).First();
        return DistanceToEnemies(best) > current ? CombatDecision.MoveTo(best) : null;
    }

    private static CombatDecision? DecideDodge(CombatSession combat, Combatant self, Dictionary<HexCoord, int> reachable)
    {
        Combatant? threat = combat.EnemiesOf(self).FirstOrDefault(e => e.Prepared?.Target == self && combat.CanTargetFrom(e.Prepared.Card, e.Position, self));
        if (threat?.Prepared is not { } strike)
        {
            return null;
        }

        HexCoord? safe = reachable.Keys
            .Where(c => c != self.Position && !combat.IsOccupied(c, self))
            .Where(c => { int d = c.DistanceTo(threat.Position); return d > strike.Card.MaxRange || d < strike.Card.MinRange; })
            .OrderBy(c => reachable[c])
            .Cast<HexCoord?>()
            .FirstOrDefault();

        return safe is { } cell ? CombatDecision.MoveTo(cell) : null;
    }

    private static CombatDecision? BestPlayableCard(CombatSession combat, Combatant self)
    {
        CombatDecision? best = null;
        int bestScore = 0;

        foreach (CardInstance card in self.Cards.Hand)
        {
            if (combat.CardCost(self, card) > self.DecisionPoints)
            {
                continue;
            }

            IEnumerable<Combatant?> targets = card.Definition.Targeting == CardTargeting.Enemy
                ? combat.ValidTargets(self, card).Cast<Combatant?>()
                : new Combatant?[] { null };

            foreach (Combatant? target in targets)
            {
                int score = Score(combat, self, card.Definition, target);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = CombatDecision.Play(card, target);
                }
            }
        }

        return best;
    }

    private static CombatDecision? DecideApproachForCard(CombatSession combat, Combatant self, Dictionary<HexCoord, int> reachable)
    {
        HexCoord? bestCell = null;
        int bestScore = 0;
        int bestSteps = int.MaxValue;

        foreach (CardInstance card in self.Cards.Hand.Where(c => c.Definition.Targeting == CardTargeting.Enemy))
        {
            int cardCost = combat.CardCost(self, card);
            foreach ((HexCoord cell, int steps) in reachable)
            {
                if (steps == 0 || combat.MoveCost(self, steps) + cardCost > self.DecisionPoints)
                {
                    continue;
                }

                foreach (Combatant enemy in combat.EnemiesOf(self))
                {
                    if (!combat.CanTargetFrom(card.Definition, cell, enemy))
                    {
                        continue;
                    }

                    int score = Score(combat, self, card.Definition, enemy);
                    if (score > bestScore || (score == bestScore && score > 0 && steps < bestSteps))
                    {
                        bestScore = score;
                        bestSteps = steps;
                        bestCell = cell;
                    }
                }
            }
        }

        return bestCell is { } destination ? CombatDecision.MoveTo(destination) : null;
    }

    private static int Score(CombatSession combat, Combatant self, CardDefinition card, Combatant? target)
    {
        // Se débarrasser d'un statut encombrant est toujours un peu utile.
        int score = card.Kind == CardKind.Status ? 3 : 0;
        foreach (ICardEffect effect in card.Effects)
        {
            int effectScore = effect.Score(combat, self, target);
            if (effectScore > 0 && effect is AddStatusCardEffect)
            {
                effectScore += self.Ai?.StatusPreference ?? 0;
            }

            score += effectScore;
        }

        return score;
    }
}
