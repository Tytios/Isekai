using System.Linq;
using Isekai.Simulation.Town;
using Isekai.Simulation.World;
using Xunit;

namespace Isekai.Simulation.Tests;

public class BlessingsTests
{
    [Fact]
    public void AGod_ListensOnceADay_WhateverTheAltar_AndOthersStillListen()
    {
        var blessings = new Blessings();
        Assert.True(blessings.Receive(Boon.Ore, 4, 100));
        Assert.False(blessings.Receive(Boon.Ore, 4, 200));
        Assert.True(blessings.Receive(Boon.Wind, 4, 200));
        Assert.Equal(new[] { Boon.Ore, Boon.Wind }, blessings.Active(300).Select(b => b.Boon));
        Assert.True(blessings.Listens(Boon.Ore, 5));
        Assert.False(blessings.Receive(Boon.None, 4, 100));
    }

    [Fact]
    public void AHarvestBlessing_ServesThreeTimes_AndDoesNotListenAgainTheSameDay()
    {
        var blessings = new Blessings();
        blessings.Receive(Boon.Plants, 1, 0);
        Assert.Equal(new[] { true, true, true, false }, Enumerable.Range(0, 4).Select(_ => blessings.Use(Boon.Plants, 10)));
        Assert.False(blessings.Has(Boon.Plants, 10));
        Assert.False(blessings.Listens(Boon.Plants, 1));
    }

    [Fact]
    public void ABlessing_LastsAWholeDay_ThenFades()
    {
        var blessings = new Blessings();
        blessings.Receive(Boon.Road, 1, 50);
        Assert.True(blessings.Use(Boon.Road, 50 + DayClock.DayLengthSeconds - 1));
        Assert.True(blessings.Has(Boon.Road, 50 + DayClock.DayLengthSeconds - 1));
        Assert.False(blessings.Has(Boon.Road, 50 + DayClock.DayLengthSeconds));
    }

    [Fact]
    public void Saved_ThenRestored_ItIsTheSame()
    {
        var before = new Blessings();
        before.Receive(Boon.Ore, 2, 10);
        before.Use(Boon.Ore, 11);
        var after = new Blessings();
        after.Restore(before.Capture());
        Assert.Equal(before.Capture(), after.Capture());
        Assert.False(after.Listens(Boon.Ore, 2));
    }

    [Fact]
    public void BlessedFishing_BitesSooner()
    {
        var fish = new Catch(new FishKind("roach", 10, System.Array.Empty<Season>(), 6, 20, 0.35, 12, 28), 15);
        double Wait(bool eager)
        {
            var line = new FishingLine(fish, 7, 3, eager: eager);
            double time = 0;
            while (line.Stage == FishingStage.Waiting && time < 30)
            {
                line.Tick(0.05, false);
                time += 0.05;
            }

            return time;
        }

        Assert.True(Wait(true) < Wait(false) * 0.7);
    }
}
