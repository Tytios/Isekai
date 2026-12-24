using System.Linq;
using Isekai.Simulation.Hex;
using Xunit;

namespace Isekai.Simulation.Tests;

public class HexPathfinderTests
{
    [Fact]
    public void FindPath_OnOpenField_IsAsShortAsDistance()
    {
        HexMap map = TestCards.OpenField();
        var goal = new HexCoord(3, -1);

        var path = HexPathfinder.FindPath(map, HexCoord.Zero, goal);

        Assert.NotNull(path);
        Assert.Equal(HexCoord.Distance(HexCoord.Zero, goal), path!.Count);
        Assert.Equal(goal, path[^1]);
    }

    [Fact]
    public void FindPath_GoesAroundObstacles()
    {
        HexMap map = TestCards.OpenField();
        map[new HexCoord(1, 0)] = new HexCell(HexTerrain.Grass, HexFeature.Rock);

        var path = HexPathfinder.FindPath(map, HexCoord.Zero, new HexCoord(2, 0));

        Assert.NotNull(path);
        Assert.Equal(3, path!.Count);
        Assert.DoesNotContain(new HexCoord(1, 0), path);
    }

    [Fact]
    public void FindPath_ReturnsNull_WhenGoalIsWaterOrEnclosed()
    {
        HexMap map = TestCards.OpenField();
        map[new HexCoord(2, 0)] = new HexCell(HexTerrain.Water);
        Assert.Null(HexPathfinder.FindPath(map, HexCoord.Zero, new HexCoord(2, 0)));

        foreach (HexCoord n in new HexCoord(-3, 0).Neighbors().Where(map.Contains))
        {
            map[n] = new HexCell(HexTerrain.Grass, HexFeature.Trees);
        }

        Assert.Null(HexPathfinder.FindPath(map, HexCoord.Zero, new HexCoord(-3, 0)));
    }

    [Fact]
    public void FindPath_RespectsCallerBlockedCells()
    {
        HexMap map = TestCards.OpenField(1);
        var path = HexPathfinder.FindPath(map, new HexCoord(-1, 0), new HexCoord(1, 0), c => c == HexCoord.Zero);

        Assert.NotNull(path);
        Assert.DoesNotContain(HexCoord.Zero, path!);
    }

    [Fact]
    public void Reachable_CountsCellsWithinSteps()
    {
        HexMap map = TestCards.OpenField();

        var reachable = HexPathfinder.Reachable(map, HexCoord.Zero, 2);

        Assert.Equal(19, reachable.Count); // 3r² + 3r + 1 pour r = 2
        Assert.Equal(0, reachable[HexCoord.Zero]);
        Assert.Equal(2, reachable[new HexCoord(2, 0)]);
    }

    [Fact]
    public void LineOfSight_IsBlockedByTreesButNotByRocks()
    {
        HexMap map = TestCards.OpenField();
        var target = new HexCoord(3, 0);
        Assert.True(HexPathfinder.HasLineOfSight(map, HexCoord.Zero, target));

        map[new HexCoord(2, 0)] = new HexCell(HexTerrain.Grass, HexFeature.Rock);
        Assert.True(HexPathfinder.HasLineOfSight(map, HexCoord.Zero, target));

        map[new HexCoord(1, 0)] = new HexCell(HexTerrain.Grass, HexFeature.Trees);
        Assert.False(HexPathfinder.HasLineOfSight(map, HexCoord.Zero, target));
    }

    [Fact]
    public void Stump_BlocksTheWay_ButNotTheView()
    {
        HexMap map = TestCards.OpenField();
        map[new HexCoord(1, 0)] = new HexCell(HexTerrain.Grass, HexFeature.Stump);

        Assert.False(map.IsWalkable(new HexCoord(1, 0)));
        Assert.True(HexPathfinder.HasLineOfSight(map, HexCoord.Zero, new HexCoord(3, 0)));
    }

    [Fact]
    public void Line_ContainsDistancePlusOneContiguousCells()
    {
        var a = new HexCoord(-2, 1);
        var b = new HexCoord(3, -2);

        var line = HexCoord.Line(a, b);

        Assert.Equal(a.DistanceTo(b) + 1, line.Count);
        Assert.Equal(a, line[0]);
        Assert.Equal(b, line[^1]);
        for (int i = 1; i < line.Count; i++)
        {
            Assert.Equal(1, line[i - 1].DistanceTo(line[i]));
        }
    }

    [Fact]
    public void BorderCells_AreTheOuterWalkableRing()
    {
        HexMap map = TestCards.OpenField(3);
        map[new HexCoord(3, 0)] = new HexCell(HexTerrain.Water);

        var border = map.BorderCells().ToHashSet();

        Assert.Equal(17, border.Count); // anneau de 18 cases, moins l'eau
        Assert.All(border, c => Assert.Equal(3, c.DistanceTo(HexCoord.Zero)));
    }

    [Fact]
    public void Extract_KeepsOnlyTheRadius()
    {
        HexMap map = TestCards.OpenField(6);

        HexMap arena = map.Extract(new HexCoord(2, 0), 2);

        Assert.Equal(19, arena.Count);
        Assert.True(arena.Contains(new HexCoord(4, 0)));
        Assert.False(arena.Contains(HexCoord.Zero.Neighbor(HexDirection.West)));
    }
}
