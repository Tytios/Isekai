using System.Linq;
using System.Numerics;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Town;
using Isekai.Simulation.World;
using Xunit;

namespace Isekai.Simulation.Tests;

public class VillagePlanTests
{
    [Fact]
    public void Pavers_StayOnTheRoadway_AndCoverIt()
    {
        var pavers = VillagePlan.Pave(7);

        Assert.All(pavers, p => Assert.True(VillagePlan.PavedDistance(p.Position) < 0.6f));
        // Marcher du porche à la place : toujours un pavé sous les pieds ou juste à côté.
        for (float y = 24f; y > 4f; y -= 0.5f)
        {
            Assert.Contains(pavers, p => Vector2.Distance(p.Position, new Vector2(0f, y)) < 1.1f);
        }
    }

    [Fact]
    public void Pavers_AreTheSameForTheSameSeed()
        => Assert.Equal(VillagePlan.Pave(3), VillagePlan.Pave(3));

    [Fact]
    public void Ground_IsWornOnTheAvenue_AndGrassyBehindTheHouses()
    {
        Assert.Equal(1f, VillagePlan.Of(VillageLayout.Crossroads).Worn(new Vector2(0f, 15f)));
        Assert.Equal(0f, VillagePlan.Of(VillageLayout.Crossroads).Worn(new Vector2(-24f, 20f)));
    }

    [Fact]
    public void Clearing_FlattensHillsAndDriesWater_ThenJoinsTheRelief()
    {
        var layout = new HexLayout(10f);
        var clearing = new Clearing(Vector2.Zero, 28f, _ => 0f);
        var lake = new TerrainRelief(_ => new HexCell(HexTerrain.Water), layout, 5, clearings: new[] { clearing });
        var wild = new TerrainRelief(_ => new HexCell(HexTerrain.Water), layout, 5);

        Assert.Equal(0f, lake.HeightAt(new Vector2(20f, 5f)));
        Assert.Equal(0f, lake.Sample(new Vector2(20f, 5f)).Water);
        Vector2 far = new(60f, 0f);
        Assert.Equal(wild.Sample(far), lake.Sample(far));
        float previous = 0f;
        for (float x = 26f; x < 40f; x += 0.1f)
        {
            float height = lake.HeightAt(new Vector2(x, 0f));
            Assert.True(System.MathF.Abs(height - previous) < 0.2f);
            previous = height;
        }
    }
}
