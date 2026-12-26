using Isekai.Simulation.World;
using Xunit;

namespace Isekai.Simulation.Tests;

public class MusterTests
{
    [Theory]
    [InlineData(1, 0, 2)] // un pillard et un archer, pas toute la bande
    [InlineData(2, 0, 2)]
    [InlineData(3, 0, 3)]
    [InlineData(4, 0, 3)]
    [InlineData(5, 0, 4)] // plus personne n'hésite
    [InlineData(1, 2, 4)] // à trois, ils viennent tous
    public void ABeginner_DoesNotFaceTheWholeBand(int hero, int allies, int expected)
        => Assert.Equal(expected, Muster.Size(new[] { 1, 2, 2, 3 }, hero, allies));

    [Fact]
    public void ThreeWeakOnes_AreStillTooMany_ForTheFirstDays() => Assert.Equal(2, Muster.Size(new[] { 1, 1, 1 }, 1));

    [Fact]
    public void TheOneWhoStarts_AlwaysFights() => Assert.Equal(1, Muster.Size(new[] { 12, 1 }, 1));
}
