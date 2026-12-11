using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;

namespace Isekai.Simulation.World;

/// <summary>
/// Génère la zone d'essai de la vertical slice, en grandes dalles : prairies, massifs de forêt,
/// zones rocheuses, collines et un lac.
/// </summary>
/// <remarks>
/// <para>
/// Chaque case est une <b>grande dalle</b> du monde (exploration). Son décor décrit ce qu'elle
/// contient (une forêt, des rochers…), il ne bloque pas la marche : seule l'eau arrête le héros
/// (<see cref="HexMap.FeaturesBlockMovement"/> est faux). Forêts et collines cachent ce qu'il y
/// a derrière elles. Quand un combat éclate, sa carte en petites cases est tirée de la dalle
/// (<see cref="CombatArenaGenerator"/>).
/// </para>
/// <para>
/// Provisoire : le vrai monde sera fait de chunks (notes de conception §5). La génération est
/// entièrement déterminée par la graine, pour que la zone soit identique à chaque lancement.
/// </para>
/// </remarks>
public static class SandboxWorldGenerator
{
    /// <summary>Crée une carte circulaire de rayon <paramref name="radius"/>.</summary>
    /// <param name="radius">Rayon de la zone, en dalles.</param>
    /// <param name="seed">Graine : même graine, même zone.</param>
    /// <param name="clearings">Dalles qui doivent rester des prairies, avec leurs voisines (départ, camp).</param>
    public static HexMap Generate(int radius, int seed, params HexCoord[] clearings)
    {
        var random = new SeededRandom(seed);
        var map = new HexMap { FeaturesBlockMovement = false };
        var lakeCenter = new HexCoord(radius / 3, -radius / 2);

        // Massifs de forêt : quelques centres, et les dalles proches deviennent des bois.
        List<(HexCoord Center, int Size)> forests = Enumerable.Range(0, radius / 2 + 2)
            .Select(_ => (new HexCoord(random.Next(-radius, radius + 1), random.Next(-radius, radius + 1)), random.Next(1, 3)))
            .ToList();

        foreach (HexCoord coord in HexCoord.Range(HexCoord.Zero, radius))
        {
            if (coord.DistanceTo(lakeCenter) <= 1)
            {
                map[coord] = new HexCell(HexTerrain.Water);
                continue;
            }

            // Tirage dans l'ordre fixe des cases : reproductible pour une même graine.
            int roll = random.Next(0, 100);
            bool inForest = forests.Any(f => coord.DistanceTo(f.Center) <= f.Size);
            HexFeature feature = inForest && roll < 80 ? HexFeature.Trees : roll switch
            {
                < 6 => HexFeature.Trees,
                < 12 => HexFeature.Rock,
                < 16 => HexFeature.Hill,
                _ => HexFeature.None,
            };

            map[coord] = new HexCell(HexTerrain.Grass, feature);
        }

        foreach (HexCoord clearing in clearings)
        {
            foreach (HexCoord coord in HexCoord.Range(clearing, 1))
            {
                if (map.Contains(coord))
                {
                    map[coord] = new HexCell(HexTerrain.Grass);
                }
            }
        }

        return map;
    }
}
