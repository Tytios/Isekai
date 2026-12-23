using Isekai.Simulation.World;
using Xunit;

namespace Isekai.Simulation.Tests;

public class DayCycleTests
{
    private static readonly float[] Hours = { 5f, 8f, 18f, 22f };

    [Theory]
    [InlineData(5, 0, 1, 0f)]
    [InlineData(6.5, 0, 1, 0.5f)]
    [InlineData(13, 1, 2, 0.5f)]
    [InlineData(22, 3, 0, 0f)]
    [InlineData(1.5, 3, 0, 0.5f)] // après minuit, on va toujours vers l'aube du lendemain
    public void Locate_FindsTheStepsAroundTheHour(double hour, int from, int to, float blend)
    {
        (int From, int To, float Blend) found = DayCycle.Locate(Hours, hour);

        Assert.Equal((from, to), (found.From, found.To));
        Assert.Equal(blend, found.Blend, 3);
    }

    [Fact]
    public void Locate_AcceptsASingleStep() => Assert.Equal((0, 0), (DayCycle.Locate(new[] { 12f }, 3).From, DayCycle.Locate(new[] { 12f }, 3).To));

    [Fact]
    public void Course_TheSunRulesTheDay_ThenTheMoon()
    {
        Assert.True(DayCycle.Course(13).Sun);
        Assert.Equal(0.5f, DayCycle.Course(13).Progress, 3);
        Assert.False(DayCycle.Course(1).Sun);
        Assert.Equal(0.5f, DayCycle.Course(1).Progress, 3);
    }
}
