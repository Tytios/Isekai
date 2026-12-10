using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.World;
using Xunit;

namespace Isekai.Simulation.Tests;

public class WorldTests
{
    [Fact]
    public void Generator_IsDeterministic_AndKeepsClearingsFree()
    {
        var clearing = new HexCoord(4, 2);
        HexMap a = SandboxWorldGenerator.Generate(10, 42, HexCoord.Zero, clearing);
        HexMap b = SandboxWorldGenerator.Generate(10, 42, HexCoord.Zero, clearing);

        Assert.Equal(a.Cells.ToList(), b.Cells.ToList());
        Assert.All(HexCoord.Range(clearing, 1), c => Assert.True(a.IsWalkable(c)));
        Assert.Contains(a.Cells, kv => kv.Value.Feature == HexFeature.Trees);
        Assert.Contains(a.Cells, kv => kv.Value.Terrain == HexTerrain.Water);
    }

    [Fact]
    public void Perception_NeedsRangeAndSight()
    {
        HexMap map = TestCards.OpenField();
        Assert.True(ExplorationAi.Perceives(map, HexCoord.Zero, new HexCoord(3, 0), 3));
        Assert.False(ExplorationAi.Perceives(map, HexCoord.Zero, new HexCoord(4, 0), 3));

        map[new HexCoord(1, 0)] = new HexCell(HexTerrain.Grass, HexFeature.Trees);
        Assert.False(ExplorationAi.Perceives(map, HexCoord.Zero, new HexCoord(3, 0), 3));
    }

    [Fact]
    public void WeakMonster_AvoidsMuchStrongerHero_AndStepsAway()
    {
        Assert.True(ExplorationAi.Avoids(monsterLevel: 1, heroLevel: 10, avoidLevelGap: 5));
        Assert.False(ExplorationAi.Avoids(monsterLevel: 3, heroLevel: 4, avoidLevelGap: 5));

        HexCoord? step = ExplorationAi.PickAvoidStep(TestCards.OpenField(), HexCoord.Zero, new HexCoord(-2, 0), new HashSet<HexCoord>());
        Assert.NotNull(step);
        Assert.Equal(3, step!.Value.DistanceTo(new HexCoord(-2, 0)));
    }

    [Fact]
    public void WanderStep_StaysOnLeash()
    {
        HexMap map = TestCards.OpenField();
        var random = new SeededRandom(5);
        var home = HexCoord.Zero;
        HexCoord position = home;

        for (int i = 0; i < 50; i++)
        {
            position = ExplorationAi.PickWanderStep(map, position, home, 2, random, new HashSet<HexCoord>()) ?? position;
            Assert.True(position.DistanceTo(home) <= 2);
        }
    }
}
