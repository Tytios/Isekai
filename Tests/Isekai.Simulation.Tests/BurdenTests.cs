using System.Linq;
using Isekai.Simulation.Common;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Town;
using Xunit;

namespace Isekai.Simulation.Tests;

public class BurdenTests
{
    [Fact]
    public void PlusOnEstLourdMoinsOnVaVite()
    {
        double before = 1;
        for (double load = 0; load < 2.5; load += 0.05)
        {
            double speed = Burden.Speed(load);
            Assert.True(speed <= before + 1e-9, $"à {load:0.00}, on irait plus vite");
            before = speed;
        }

        Assert.Equal(1, Burden.Speed(0.5));
        Assert.True(Burden.Speed(1) > 0.85);
        Assert.InRange(Burden.Speed(1.99), 0.2, 0.3);
        Assert.Equal(0, Burden.Speed(2));
    }

    [Fact]
    public void OnNeCourtPlusBienAvantDeNePlusMarcher()
    {
        Assert.True(Burden.CanSprint(1.1));
        Assert.False(Burden.CanSprint(1.3));
        Assert.True(Burden.Speed(1.3) > 0.5);
    }

    [Fact]
    public void LeNiveauEtLaMonturePortentDavantage()
    {
        Assert.Equal(30, Burden.Capacity(1));
        Assert.True(Burden.Capacity(10) > Burden.Capacity(1));
        Assert.Equal(Burden.Capacity(4) + 60, Burden.Capacity(4, 60));
    }
}

public class ButcheryTests
{
    private static readonly LootDrop[] Wolf = { new("wolf", "pelt", 0.6f), new("wolf", "fang", 0.9f), new("wolf", "heart", 0.05f) };

    [Theory]
    [InlineData(0, 0)]
    [InlineData(8, 1)]
    [InlineData(45, 3)]
    [InlineData(400, 6)]
    public void UneBeteSeDebiteEnQuartiersLourds(double kilos, int quarters)
    {
        Assert.Equal(quarters, Butchery.Quarters(kilos));
        Assert.Equal(kilos, Butchery.QuarterWeight(kilos) * quarters, 0);
    }

    [Fact]
    public void UnQuartierGardeSonEspece()
    {
        Assert.Equal("dire_wolf", Butchery.SpeciesOf(Butchery.QuarterOf("dire_wolf")));
        Assert.Null(Butchery.SpeciesOf("wolf_pelt"));
    }

    [Fact]
    public void OnApprendADemantelerSeul()
    {
        Assert.Equal(0, Butchery.YieldAlone(1));
        Assert.Equal(0, Butchery.YieldAlone(Butchery.AloneLevel - 1));
        Assert.InRange(Butchery.YieldAlone(Butchery.AloneLevel), 0.5, 0.7);
        Assert.Equal(1, Butchery.YieldAlone(Crafts.MaxLevel));
    }

    [Fact]
    public void DemantelerFinementRendPlusQueLaHate()
    {
        int Total(double yield) => Enumerable.Range(0, 200).Sum(i => Butchery.Dismantle(Wolf, 3, yield, new SeededRandom(i)).Values.Sum());
        Assert.True(Total(1) > Total(0.6) * 1.4);
        Assert.InRange(Total(1) / 600.0, 1.7, 2.3);
    }

    [Fact]
    public void LaGuildePrendSaPartEtRienDePlus()
    {
        for (int seed = 0; seed < 50; seed++)
        {
            var random = new SeededRandom(seed);
            var parts = Butchery.Dismantle(Wolf, 6, 1, random);
            int before = parts.Values.Sum();
            var share = Butchery.TakeShare(parts, random);
            Assert.Equal(before, parts.Values.Sum() + share.Values.Sum());
            Assert.InRange(share.Values.Sum(), 0, (before / 5) + 1);
            Assert.All(parts.Values, v => Assert.True(v > 0));
        }

        Assert.Equal(80, Butchery.AfterCommission(100));
    }
}
