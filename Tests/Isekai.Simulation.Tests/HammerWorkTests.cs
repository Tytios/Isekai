using System;
using System.Linq;
using Isekai.Simulation.Common;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Town;
using Xunit;

namespace Isekai.Simulation.Tests;

public class HammerWorkTests
{
    [Fact]
    public void EveryBlowOnTheGlimmer_MakesAPerfectPiece()
    {
        var work = new HammerWork(1, new SeededRandom(4));
        while (!work.IsDone)
        {
            Assert.True(work.CanBePerfect);
            Assert.True(work.Strike(work.Spot + 0.05, 0.1, 0.0));
        }

        Assert.True(work.IsPerfect);
    }

    [Theory]
    [InlineData(0.5, 0.0)]
    [InlineData(0.0, 0.2)]
    [InlineData(0.0, -0.2)]
    public void OneBlowBesideOrTooLate_StillFinishesThePiece(double off, double late)
    {
        var work = new HammerWork(3, new SeededRandom(9));
        double beside = work.Spot > 0.5 ? work.Spot - off : work.Spot + off;
        Assert.False(work.Strike(beside, 0.1, late));
        Assert.False(work.CanBePerfect);
        while (!work.IsDone)
        {
            work.Strike(work.Spot, 0.1, 0.0);
        }

        Assert.Equal(HammerWork.Blows, work.Struck);
        Assert.False(work.IsPerfect);
    }

    [Fact]
    public void TheMetalCoolsWhenTooManyGlimmersPass()
    {
        var work = new HammerWork(1, new SeededRandom(2));
        for (int i = 0; i < HammerWork.SpareGlimmers; i++)
        {
            work.Fade();
            Assert.True(work.CanBePerfect);
        }

        work.Fade();
        Assert.True(work.IsCold);
        Assert.False(work.Strike(work.Spot, 1.0, 0.0));
    }

    [Fact]
    public void TheGlimmerMoves_AndLastsLongerWithTheTrade()
    {
        var work = new HammerWork(1, new SeededRandom(7));
        foreach (int _ in Enumerable.Range(0, 50))
        {
            double before = work.Spot;
            work.Fade();
            Assert.InRange(work.Spot, 0.0, 1.0);
            Assert.True(Math.Abs(work.Spot - before) >= 0.29);
        }

        Assert.True(new HammerWork(5, new SeededRandom(7)).Window > work.Window);
    }

    [Theory]
    [InlineData(1, 2, 0)]
    [InlineData(1, 3, 1)]
    [InlineData(1, 4, 2)]
    [InlineData(4, 3, 2)]
    [InlineData(4, 4, 4)]
    public void GoodWork_GivesMore(int count, int good, int extra) => Assert.Equal(extra, HammerWork.Extra(count, good));

    [Fact]
    public void AFinePiece_LastsLonger_AndAPerfectOneReplacesIt()
    {
        var upkeep = new Upkeep();
        upkeep.Forged("short_sword", 3);
        Assert.True(upkeep.IsFine("short_sword"));
        Assert.Equal(48, upkeep.Solidity("short_sword", 40));
        upkeep.Forged("short_sword", 4);
        Assert.False(upkeep.IsFine("short_sword"));
        Assert.True(upkeep.IsPerfect("short_sword"));
    }

    [Fact]
    public void APerfectPiece_LastsLonger_UntilItIsLost()
    {
        var upkeep = new Upkeep(perfect: new[] { "short_sword" });
        Assert.Equal(56, upkeep.Solidity("short_sword", 40));
        Assert.Equal(40, upkeep.Solidity("battle_axe", 40));
        upkeep.Forget("short_sword");
        Assert.Equal(40, upkeep.Solidity("short_sword", 40));
    }
}
