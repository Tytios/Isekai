using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Hex;

namespace Isekai.Simulation.World;

/// <summary>Où se dressent les grands repères du paysage : un par région, assez loin du village pour donner envie d'y aller.</summary>
public static class Landmarks
{
    /// <summary>Distance au village, en dalles.</summary>
    public const int Near = 5, Far = 10;

    /// <summary>Deux repères plus proches se confondraient à l'horizon.</summary>
    public const int Apart = 7;

    /// <summary>Choisit une dalle par région. Déterminé par la graine ; une région sans place n'en a pas.</summary>
    /// <param name="regions">Le centre de chaque région, dans l'ordre.</param>
    /// <param name="cellAt">Contenu d'une dalle, chargée ou non.</param>
    /// <param name="seed">Graine du monde.</param>
    /// <param name="allowed">Faux là où il gênerait (villages, routes, ruines, donjons).</param>
    /// <returns>Pour chaque région servie, son rang et la dalle.</returns>
    public static IReadOnlyList<(int Region, HexCoord Cell)> Place(IReadOnlyList<HexCoord> regions, Func<HexCoord, HexCell> cellAt, int seed, Func<HexCoord, bool> allowed)
    {
        var placed = new List<(int Region, HexCoord Cell)>();
        for (int i = 0; i < regions.Count; i++)
        {
            HexCoord center = regions[i];
            // Au sec jusqu'aux voisines : leur pied fait plus d'une dalle de large.
            foreach (HexCoord cell in HexCoord.Range(center, Far)
                .Where(c => c.DistanceTo(center) >= Near)
                .OrderBy(c => ProceduralTerrain.Hash(c.Q, c.R, seed + 977)).ThenBy(c => c.Q).ThenBy(c => c.R))
            {
                if (cell.Neighbors().Append(cell).All(c => cellAt(c).Terrain != HexTerrain.Water)
                    && regions.All(r => r.DistanceTo(cell) >= Near) && placed.All(p => p.Cell.DistanceTo(cell) >= Apart) && allowed(cell))
                {
                    placed.Add((i, cell));
                    break;
                }
            }
        }

        return placed;
    }
}
