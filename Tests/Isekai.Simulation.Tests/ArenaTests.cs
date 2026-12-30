using System;
using System.Linq;
using Isekai.Simulation.Hex;
using Isekai.Simulation.World;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>Deux échelles : grandes dalles en exploration, petites cases en combat.</summary>
public class ArenaTests
{
    private static readonly HexCell?[] Plains = Enumerable.Repeat<HexCell?>(new HexCell(HexTerrain.Grass), 6).ToArray();

    private static int CountTrees(HexMap map) => map.Cells.Count(kv => kv.Value.Feature == HexFeature.Trees);

    [Fact]
    public void ForestTile_MakesAWoodedArena_PlainTileAnOpenOne()
    {
        (HexCoord hero, HexCoord monster) = CombatArenaGenerator.StartCells(HexDirection.East, 1, 5);
        HexMap forest = CombatArenaGenerator.Generate(new HexCell(HexTerrain.Grass, HexFeature.Trees), Plains, 5, 5, 3, new[] { hero, monster });
        HexMap plain = CombatArenaGenerator.Generate(new HexCell(HexTerrain.Grass), Plains, 5, 5, 3, new[] { hero, monster });

        Assert.True(CountTrees(forest) > CountTrees(plain) * 2);
        Assert.True(forest.IsWalkable(hero));
        Assert.True(forest.IsWalkable(monster));
        Assert.NotNull(HexPathfinder.FindPath(forest.Extract(HexCoord.Zero, 5), hero, monster));
    }

    [Fact]
    public void Arena_IsDeterministic_AndNeighborLakeFloodsItsSide()
    {
        var neighbors = Plains.ToArray();
        neighbors[(int)HexDirection.West] = new HexCell(HexTerrain.Water);
        HexCoord[] starts = { new(-1, 0), new(2, 0) };

        HexMap a = CombatArenaGenerator.Generate(new HexCell(HexTerrain.Grass), neighbors, 5, 7, 9, starts);
        HexMap b = CombatArenaGenerator.Generate(new HexCell(HexTerrain.Grass), neighbors, 5, 7, 9, starts);

        Assert.Equal(a.Cells.ToList(), b.Cells.ToList());
        Assert.Contains(a.Cells, kv => kv.Value.Terrain == HexTerrain.Water && kv.Key.Q < 0);
        Assert.DoesNotContain(a.Cells, kv => kv.Value.Terrain == HexTerrain.Water && kv.Key.Q > 2);
    }

    [Fact]
    public void StartCells_FaceEachOther_FartherWhenFartherInTheWorld()
    {
        (HexCoord heroNear, HexCoord monsterNear) = CombatArenaGenerator.StartCells(HexDirection.NorthEast, 1, 5);
        (HexCoord heroFar, HexCoord monsterFar) = CombatArenaGenerator.StartCells(HexDirection.NorthEast, 2, 5);

        Assert.Equal(4, heroNear.DistanceTo(monsterNear));
        Assert.Equal(6, heroFar.DistanceTo(monsterFar));
        Assert.Equal(HexDirection.NorthEast, CombatArenaGenerator.DirectionBetween(heroNear, monsterNear));
    }

    [Fact]
    public void Pack_StartsTogether_AwayFromTheHero()
    {
        var hero = new HexCoord(-2, 0);
        var anchor = new HexCoord(2, 0);
        var cells = CombatArenaGenerator.GroupCells(anchor, hero, 3, 5);

        Assert.Equal(3, cells.Distinct().Count());
        Assert.Equal(anchor, cells[0]);
        Assert.All(cells, c => Assert.True(c.DistanceTo(anchor) <= 2 && c.DistanceTo(hero) >= 2));
    }

    [Fact]
    public void WorldForest_IsWalkable_ButBlocksSight()
    {
        HexMap world = SandboxWorldGenerator.Generate(8, 42, HexCoord.Zero);
        HexCoord forest = world.Cells.First(kv => kv.Value.Feature == HexFeature.Trees).Key;

        Assert.True(world.IsWalkable(forest));
        Assert.True(world.BlocksSight(forest));
    }

    /// <summary>Hors du terrain, rien d'utilisable : seulement des arbres, à deux cases du bord.</summary>
    [Fact]
    public void Surroundings_KeepOnlyDistantTrees()
    {
        var neighbors = Enumerable.Range(0, 6).Select(_ => (HexCell?)new HexCell(HexTerrain.Grass, HexFeature.Trees)).ToList();
        foreach (ArenaPlace place in Enum.GetValues<ArenaPlace>())
        {
            for (int seed = 0; seed < 20; seed++)
            {
                HexMap map = CombatArenaGenerator.Generate(new HexCell(HexTerrain.Grass, HexFeature.Trees), neighbors, 5, 12, seed, Array.Empty<HexCoord>(), place);
                Assert.All(map.Coords.Where(c => c.DistanceTo(HexCoord.Zero) > 5), c => Assert.True(map[c].Feature == HexFeature.None || (map[c].Feature == HexFeature.Trees && c.DistanceTo(HexCoord.Zero) >= 7)));
            }
        }
    }
}
