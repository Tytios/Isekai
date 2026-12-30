using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Hex;

namespace Isekai.Simulation.World;

/// <summary>Où un lieu de croyance a un sens : l'autel des pêcheurs est au bord de l'eau, pas au milieu d'un champ.</summary>
public enum ShrineGround
{
    /// <summary>Au bord d'un chemin, jamais dessus.</summary>
    Roadside,

    /// <summary>Une clairière, contre les arbres.</summary>
    Forest,

    /// <summary>La berge.</summary>
    Shore,

    /// <summary>Contre les rochers.</summary>
    Rocks,

    /// <summary>À découvert, contre une colline.</summary>
    Heights,
}

/// <summary>Un lieu de croyance à placer autour de chaque région.</summary>
/// <param name="Id">Lequel.</param>
/// <param name="Ground">Son terrain.</param>
/// <param name="Near">Au plus près de la région, en dalles après son bord.</param>
/// <param name="Far">Au plus loin.</param>
public sealed record ShrineNeed(string Id, ShrineGround Ground, int Near, int Far);

/// <summary>
/// Les lieux de culte et les petits autels, parsemés autour des villages. Tout se déduit de la graine : deux joueurs voient
/// les mêmes. Là où le terrain ne s'y prête pas, il n'y en a simplement pas.
/// </summary>
public static class Shrines
{
    /// <summary>Dalles entre deux autels, quels qu'ils soient.</summary>
    public const int Apart = 3;

    /// <summary>Dalles entre deux lieux de la même croyance.</summary>
    public const int ApartSame = 9;

    /// <param name="needs">Ce qu'il faut autour de chaque région, le plus important d'abord.</param>
    /// <param name="regions">Le centre de chaque région, et son rayon en dalles.</param>
    /// <param name="cellAt">Contenu d'une dalle, chargée ou non.</param>
    /// <param name="onRoad">Un chemin passe-t-il sur cette dalle ?</param>
    /// <param name="seed">Graine du monde.</param>
    /// <param name="allowed">Faux là où il gênerait. Demandé en dernier : c'est la question qui coûte.</param>
    public static IReadOnlyList<(string Id, HexCoord Cell)> Place(IReadOnlyList<ShrineNeed> needs, IReadOnlyList<(HexCoord Cell, int Radius)> regions, Func<HexCoord, HexCell> cellAt, Func<HexCoord, bool> onRoad, int seed, Func<string, HexCoord, bool> allowed)
    {
        var placed = new List<(string Id, HexCoord Cell)>();
        foreach (ShrineNeed need in needs)
        {
            foreach ((HexCoord center, int radius) in regions)
            {
                IEnumerable<HexCoord> around = HexCoord.Range(center, radius + need.Far)
                    .Where(c => c.DistanceTo(center) >= radius + need.Near)
                    .OrderBy(c => ProceduralTerrain.Hash(c.Q, c.R, seed + 1409 + (int)need.Ground)).ThenBy(c => c.Q).ThenBy(c => c.R);
                foreach (HexCoord cell in around)
                {
                    if (placed.All(p => p.Cell.DistanceTo(cell) >= (p.Id == need.Id ? ApartSame : Apart)) && Suits(cell, need.Ground, cellAt, onRoad) && allowed(need.Id, cell))
                    {
                        placed.Add((need.Id, cell));
                        break;
                    }
                }
            }
        }

        return placed;
    }

    /// <summary>La dalle elle-même est toujours dégagée et au sec ; c'est ce qui l'entoure qui décide.</summary>
    public static bool Suits(HexCoord cell, ShrineGround ground, Func<HexCoord, HexCell> cellAt, Func<HexCoord, bool> onRoad)
    {
        HexCell here = cellAt(cell);
        if (here.Terrain == HexTerrain.Water || here.Feature != HexFeature.None || onRoad(cell))
        {
            return false;
        }

        List<HexCell> around = cell.Neighbors().Select(cellAt).ToList();
        int Wet() => around.Count(c => c.Terrain == HexTerrain.Water);
        int With(HexFeature feature) => around.Count(c => c.Feature == feature);
        return ground switch
        {
            ShrineGround.Roadside => Wet() == 0 && around.Count(c => c.Feature == HexFeature.None) >= 4 && cell.Neighbors().Any(onRoad),
            ShrineGround.Forest => Wet() == 0 && With(HexFeature.Trees) >= 2,
            ShrineGround.Shore => Wet() is >= 1 and <= 4,
            ShrineGround.Rocks => Wet() == 0 && With(HexFeature.Rock) >= 1,
            _ => Wet() == 0 && With(HexFeature.Hill) >= 1 && With(HexFeature.Trees) <= 1,
        };
    }

    /// <summary>Un dieu ne se dérange qu'une fois par jour.</summary>
    /// <param name="lastDay">Le jour de la dernière visite (<c>null</c> : jamais).</param>
    /// <param name="today">Aujourd'hui.</param>
    public static bool IsListening(int? lastDay, int today) => lastDay is not { } day || day < today;
}
