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
        => FindPath(map, start, goal, new HexTravel { IsBlocked = isBlocked });

    // Coût d'un pas dans la recherche : bien plus lourd qu'une case à contourner, pour que le
    // chemin reste toujours le plus court et n'évite le feu qu'à longueur égale.
    private const int StepWeight = 64;

    /// <summary>Plus court chemin selon des règles de marche particulières (glace, toiles, feu).</summary>
    public static List<HexCoord>? FindPath(HexMap map, HexCoord start, HexCoord goal, HexTravel travel)
    {
        if (start == goal)
        {
            return new List<HexCoord>();
        }

        if (!travel.CanEnter(map, goal))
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
                if (!travel.CanEnter(map, next))
                {
                    continue;
                }

                int newCost = cost[current] + travel.StepsInto(next) * StepWeight + (travel.IsAvoided?.Invoke(next) == true ? 1 : 0);
                if (cost.TryGetValue(next, out int known) && known <= newCost)
                {
                    continue;
                }

                cost[next] = newCost;
                cameFrom[next] = current;
                frontier.Enqueue(next, newCost + next.DistanceTo(goal) * StepWeight);
            }
        }

        return null;
    }

    /// <summary>
    /// Toutes les cases atteignables en au plus <paramref name="maxSteps"/> pas, avec leur
    /// nombre de pas. La case de départ est incluse, à 0 pas.
    /// </summary>
    public static Dictionary<HexCoord, int> Reachable(HexMap map, HexCoord start, int maxSteps, Func<HexCoord, bool>? isBlocked = null)
        => Reachable(map, start, maxSteps, new HexTravel { IsBlocked = isBlocked });

    /// <summary>Cases atteignables selon des règles de marche particulières (algorithme de Dijkstra).</summary>
    public static Dictionary<HexCoord, int> Reachable(HexMap map, HexCoord start, int maxSteps, HexTravel travel)
    {
        var steps = new Dictionary<HexCoord, int> { [start] = 0 };
        // À nombre de pas égal, premier arrivé, premier servi : l'ordre des cases reste le même
        // d'une machine à l'autre (l'IA départage parfois deux cases par cet ordre).
        var queue = new PriorityQueue<HexCoord, (int Steps, int Order)>();
        int order = 0;
        queue.Enqueue(start, (0, order));

        while (queue.TryDequeue(out HexCoord current, out (int Steps, int Order) priority))
        {
            if (priority.Steps > steps[current])
            {
                continue;
            }

            foreach (HexCoord next in current.Neighbors())
            {
                if (!travel.CanEnter(map, next))
                {
                    continue;
                }

                int total = priority.Steps + travel.StepsInto(next);
                if (total > maxSteps || (steps.TryGetValue(next, out int known) && known <= total))
                {
                    continue;
                }

                steps[next] = total;
                queue.Enqueue(next, (total, ++order));
            }
        }

        return steps;
    }

    /// <summary>
    /// Ligne de vue entre deux cases : aucune case intermédiaire ne doit bloquer la vue.
    /// Les deux extrémités ne comptent pas (on voit depuis un bosquet et on voit sa cible).
    /// </summary>
    /// <param name="map">Le terrain.</param>
    /// <param name="from">D'où l'on regarde.</param>
    /// <param name="to">Ce qu'on regarde.</param>
    /// <param name="cleared">Cases dont l'obstacle n'est plus debout.</param>
    public static bool HasLineOfSight(HexMap map, HexCoord from, HexCoord to, IReadOnlySet<HexCoord>? cleared = null)
    {
        List<HexCoord> line = HexCoord.Line(from, to);
        for (int i = 1; i < line.Count - 1; i++)
        {
            if ((map.BlocksSight(line[i]) && cleared?.Contains(line[i]) != true) || !map.Contains(line[i]))
            {
                return false;
            }
        }

        return true;
    }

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
