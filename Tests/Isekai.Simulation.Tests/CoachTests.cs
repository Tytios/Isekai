using Isekai.Simulation.Town;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>La carriole des voyageurs.</summary>
public class CoachTests
{
    private static readonly CoachRoad[] Roads = { new(0, 1, 100), new(1, 2, 100), new(0, 2, 350), new(3, 4, 10) };

    [Fact]
    public void Distance_TakesTheShortestWay()
    {
        Assert.Equal(200, Coach.Distance(Roads, 0, 2));
        Assert.Equal(200, Coach.Distance(Roads, 2, 0));
        Assert.Equal(0, Coach.Distance(Roads, 1, 1));
    }

    [Fact]
    public void Distance_IsNullWithoutARoad() => Assert.Null(Coach.Distance(Roads, 0, 4));

    [Fact]
    public void Trip_CostsMoreWhenLonger_ButStaysModest()
    {
        CoachTrip near = Coach.Trip(120), far = Coach.Trip(900);
        Assert.True(near.Price < far.Price && near.Hours < far.Hours);
        Assert.InRange(far.Price, 10, 30);
        Assert.InRange(far.Hours, 2, 6);
    }
}
