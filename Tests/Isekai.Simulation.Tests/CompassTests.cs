using Isekai.Simulation.World;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>Boussole : le nord est en haut de la carte, et l'on tourne du côté le plus court.</summary>
public class CompassTests
{
    [Theory]
    [InlineData(0, -1, 0)]
    [InlineData(1, 0, 90)]
    [InlineData(0, 1, 180)]
    [InlineData(-1, 0, 270)]
    [InlineData(-1, -1, 315)]
    public void Bearing_FollowsTheMap(float x, float z, float expected) => Assert.Equal(expected, Compass.Bearing(x, z), 2);

    [Theory]
    [InlineData(0, 90, 90)]
    [InlineData(350, 10, 20)]
    [InlineData(10, 350, -20)]
    [InlineData(90, 270, 180)]
    public void Turn_TakesTheShortWay(float heading, float bearing, float expected) => Assert.Equal(expected, Compass.Turn(heading, bearing), 2);
}
