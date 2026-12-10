using System;
using System.Collections.Generic;

namespace Isekai.Simulation.Hex;

/// <summary>
/// Recherche de chemins et de zones atteignables sur une <see cref="HexMap"/>.
/// </summary>
/// <remarks>
/// Chaque pas d'une case à sa voisine coûte 1. Les cases bloquées sont celles qui ne sont pas
/// praticables, plus celles que l'appelant interdit (<c>isBlocked</c> : par exemple les cases
/// occupées par d'autres combattants).
/// </remarks>
public static class HexPathfinder
{
    /// <summary>
    /// Plus court chemin de <paramref name="start"/> à <paramref name="goal"/> (algorithme A*).
    /// </summary>
    /// <returns>
    /// Les cases à parcourir, sans la case de départ et avec l'arrivée ; une liste vide si
    /// départ = arrivée ; <c>null</c> s'il n'existe aucun chemin.
    /// </returns>
    /// <remarks>
    /// A* explore en priorité les cases qui semblent mener au but : priorité = coût déjà
    /// parcouru + distance hexagonale restante. Cette distance ne surestime jamais le vrai coût,
    /// donc le chemin trouvé est le plus court.
    /// </remarks>
    public static List<HexCoord>? FindPath(HexMap map, HexCoord start, HexCoord goal, Func<HexCoord, bool>? isBlocked = null)
    {
        if (start == goal)
        {
            return new List<HexCoord>();
        }

        if (!CanEnter(map, goal, isBlocked))
        {
            return null;
        }

        var frontier = new PriorityQueue<HexCoord, int>();
        var cameFrom = new Dictionary<HexCoord, HexCoord>();
        var cost = new Dictionary<HexCoord, int> { [start] = 0 };
        frontier.Enqueue(start, 0);

        while (frontier.TryDequeue(out HexCoord current, out _))
        {
            if (current == goal)
            {
                return Rebuild(cameFrom, start, goal);
            }

            foreach (HexCoord next in current.Neighbors())
            {
                if (!CanEnter(map, next, isBlocked))
                {
                    continue;
                }

                int newCost = cost[current] + 1;
                if (cost.TryGetValue(next, out int known) && known <= newCost)
                {
                    continue;
                }

                cost[next] = newCost;
                cameFrom[next] = current;
                frontier.Enqueue(next, newCost + next.DistanceTo(goal));
            }
        }

        return null;
    }

    /// <summary>
    /// Toutes les cases atteignables en au plus <paramref name="maxSteps"/> pas, avec leur
    /// nombre de pas (parcours en largeur). La case de départ est incluse, à 0 pas.
    /// </summary>
    public static Dictionary<HexCoord, int> Reachable(HexMap map, HexCoord start, int maxSteps, Func<HexCoord, bool>? isBlocked = null)
    {
        var steps = new Dictionary<HexCoord, int> { [start] = 0 };
        var queue = new Queue<HexCoord>();
        queue.Enqueue(start);

        while (queue.Count > 0)
        {
            HexCoord current = queue.Dequeue();
            int currentSteps = steps[current];
            if (currentSteps >= maxSteps)
            {
                continue;
            }

            foreach (HexCoord next in current.Neighbors())
            {
                if (steps.ContainsKey(next) || !CanEnter(map, next, isBlocked))
                {
                    continue;
                }

                steps[next] = currentSteps + 1;
                queue.Enqueue(next);
            }
        }

        return steps;
    }

    /// <summary>
    /// Ligne de vue entre deux cases : aucune case intermédiaire ne doit bloquer la vue.
    /// Les deux extrémités ne comptent pas (on voit depuis un bosquet et on voit sa cible).
    /// </summary>
    public static bool HasLineOfSight(HexMap map, HexCoord from, HexCoord to)
    {
        List<HexCoord> line = HexCoord.Line(from, to);
        for (int i = 1; i < line.Count - 1; i++)
        {
            if (map.BlocksSight(line[i]) || !map.Contains(line[i]))
            {
                return false;
            }
        }

        return true;
    }

    private static bool CanEnter(HexMap map, HexCoord coord, Func<HexCoord, bool>? isBlocked)
        => map.IsWalkable(coord) && (isBlocked is null || !isBlocked(coord));

    private static List<HexCoord> Rebuild(Dictionary<HexCoord, HexCoord> cameFrom, HexCoord start, HexCoord goal)
    {
        var path = new List<HexCoord>();
        for (HexCoord current = goal; current != start; current = cameFrom[current])
        {
            path.Add(current);
        }

        path.Reverse();
        return path;
    }
}
