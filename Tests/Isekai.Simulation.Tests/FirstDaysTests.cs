using Isekai.Simulation.Progression;
using Xunit;

namespace Isekai.Simulation.Tests;

public class FirstDaysTests
{
    private static readonly FirstDay[] Days = { new("hunt", FirstDeed.Hunt), new("swap", FirstDeed.Swap), new("quest", FirstDeed.Quest) };

    [Fact]
    public void OneStepAtATime_ThenSomeoneToTell()
    {
        var days = new FirstDays(Days, "hunt");
        Assert.False(days.IsReady);
        Assert.Null(days.Tell());

        Assert.True(days.Record(FirstDeed.Hunt));
        Assert.True(days.IsReady);
        Assert.Equal("hunt", days.Tell()?.Id);
        Assert.Equal("swap", days.Current?.Id);
        Assert.False(days.IsReady);
    }

    [Fact]
    public void WhatWasDoneEarly_IsNotAskedAgain()
    {
        var days = new FirstDays(Days, "hunt");
        Assert.False(days.Record(FirstDeed.Swap));
        days.Record(FirstDeed.Hunt);
        days.Tell();

        Assert.True(days.IsReady);
    }

    [Fact]
    public void Save_BringsBackTheStepAndTheDeeds()
    {
        var days = new FirstDays(Days, "swap", new[] { FirstDeed.Quest });
        var back = new FirstDays(Days, days.Current?.Id, days.Deeds);
        back.Record(FirstDeed.Swap);
        back.Tell();

        Assert.Equal("quest", back.Current?.Id);
        Assert.True(back.IsReady);
        back.Tell();
        Assert.Null(back.Current);
    }

    [Fact]
    public void OldSaves_AndSkippers_AreDone()
    {
        Assert.Null(new FirstDays(Days, null).Current);
        var days = new FirstDays(Days, "hunt");
        days.Skip();
        Assert.Null(days.Current);
        Assert.False(days.Record(FirstDeed.Hunt));
    }
}
