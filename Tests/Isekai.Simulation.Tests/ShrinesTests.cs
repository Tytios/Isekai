using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Hex;
using Isekai.Simulation.World;
using Xunit;

namespace Isekai.Simulation.Tests;

public class ShrinesTests
{
    private static readonly ShrineNeed[] Needs =
    {
        new("spire", ShrineGround.Roadside, 2, 9), new("roots", ShrineGround.Forest, 2, 10), new("lake", ShrineGround.Shore, 2, 10),
        new("stone", ShrineGround.Rocks, 2, 10), new("wind", ShrineGround.Heights, 2, 10),
    };

    private static readonly (HexCoord, int)[] Regions = { (new HexCoord(0, 0), 2), (new HexCoord(24, 0), 2), (new HexCoord(0, 30), 8) };

    /// <summary>Un chemin tout droit, de l'eau à l'est de chaque dizaine, des bois, des rochers et des collines semés.</summary>
    private static HexCell Land(HexCoord c) => (ProceduralTerrain.Hash(c.Q, c.R, 5) % 100) switch
    {
        < 8 => new HexCell(HexTerrain.Water),
        < 30 => new HexCell(HexTerrain.Grass, HexFeature.Trees),
        < 40 => new HexCell(HexTerrain.Grass, HexFeature.Rock),
        < 50 => new HexCell(HexTerrain.Grass, HexFeature.Hill),
        _ => new HexCell(HexTerrain.Grass),
    };

    private static bool Road(HexCoord c) => c.R == 5 || c.Q == 3;

    [Fact]
    public void EveryShrine_StandsWhereItsFaithMakesSense()
    {
        IReadOnlyList<(string Id, HexCoord Cell)> placed = Shrines.Place(Needs, Regions, Land, Road, 7, (_, _) => true);

        Assert.All(Needs, n => Assert.Contains(placed, p => p.Id == n.Id));
        Assert.All(placed, p =>
        {
            Assert.True(Land(p.Cell) is { Feature: HexFeature.None, Terrain: HexTerrain.Grass } && !Road(p.Cell), $"{p.Id} gêne en {p.Cell}");
            Assert.True(Regions.All(r => p.Cell.DistanceTo(r.Item1) >= r.Item2), $"{p.Id} est dans un village");
        });
        Assert.All(placed.Where(p => p.Id == "lake"), p => Assert.Contains(p.Cell.Neighbors(), n => Land(n).Terrain == HexTerrain.Water));
        Assert.All(placed.Where(p => p.Id == "spire"), p => Assert.Contains(p.Cell.Neighbors(), Road));
    }

    [Fact]
    public void Shrines_AreSpreadOut_AndTheSameForEveryone()
    {
        IReadOnlyList<(string Id, HexCoord Cell)> placed = Shrines.Place(Needs, Regions, Land, Road, 7, (_, _) => true);

        Assert.Equal(placed, Shrines.Place(Needs, Regions, Land, Road, 7, (_, _) => true));
        foreach ((string id, HexCoord cell) in placed)
        {
            Assert.All(placed.Where(p => p.Cell != cell), p => Assert.True(p.Cell.DistanceTo(cell) >= (p.Id == id ? Shrines.ApartSame : Shrines.Apart)));
        }
    }

    [Fact]
    public void WithoutTheRightGround_ThereIsNone()
    {
        IReadOnlyList<(string Id, HexCoord Cell)> placed = Shrines.Place(Needs, Regions, _ => new HexCell(HexTerrain.Grass), Road, 7, (_, _) => true);

        Assert.All(placed, p => Assert.Equal("spire", p.Id));
        Assert.Empty(Shrines.Place(Needs, Regions, Land, Road, 7, (_, _) => false));
    }

    [Fact]
    public void Gods_ListenOnceADay()
    {
        Assert.True(Shrines.IsListening(null, 0));
        Assert.False(Shrines.IsListening(3, 3));
        Assert.True(Shrines.IsListening(3, 4));
    }
}
