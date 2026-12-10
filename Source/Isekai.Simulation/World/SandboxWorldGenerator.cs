using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;

namespace Isekai.Simulation.World;

/// <summary>
/// Génère la petite zone d'essai de la vertical slice : une prairie avec bosquets, rochers,
/// une colline et un petit lac.
/// </summary>
/// <remarks>
/// Provisoire : le vrai monde sera fait de chunks (notes de conception §5). La génération est
/// entièrement déterminée par la graine, pour que la zone soit identique à chaque lancement.
/// </remarks>
public static class SandboxWorldGenerator
{
    /// <summary>Crée une carte circulaire de rayon <paramref name="radius"/>.</summary>
    /// <param name="radius">Rayon de la zone, en cases.</param>
    /// <param name="seed">Graine : même graine, même zone.</param>
    /// <param name="clearings">Cases qui doivent rester dégagées (départ du héros, monstres…).</param>
    public static HexMap Generate(int radius, int seed, params HexCoord[] clearings)
    {
        var random = new SeededRandom(seed);
        var map = new HexMap();
        var lakeCenter = new HexCoord(radius / 3, -radius / 2);

        foreach (HexCoord coord in HexCoord.Range(HexCoord.Zero, radius))
        {
            if (coord.DistanceTo(lakeCenter) <= 1)
            {
                map[coord] = new HexCell(HexTerrain.Water);
                continue;
            }

            // Tirage dans l'ordre fixe des cases : reproductible pour une même graine.
            int roll = random.Next(0, 100);
            HexFeature feature = roll switch
            {
                < 14 => HexFeature.Trees,
                < 19 => HexFeature.Rock,
                < 20 => HexFeature.Hill,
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
