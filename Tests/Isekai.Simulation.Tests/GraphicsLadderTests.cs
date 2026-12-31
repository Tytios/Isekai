using System;
using Isekai.Simulation.Common;
using Xunit;

namespace Isekai.Simulation.Tests;

public class GraphicsLadderTests
{
    /// <summary>Parcourt l'échelle comme le jeu, pour une carte dont on connaît le coût de chaque cran.</summary>
    private static GraphicsRung Settle(Func<GraphicsRung, double> cost)
    {
        GraphicsRung rung = GraphicsRung.Fine;
        bool climbed = false;
        for (int i = 0; i < 10; i++)
        {
            if (GraphicsLadder.Next(rung, cost(rung), climbed) is not { } next)
            {
                return rung;
            }

            climbed |= next < rung;
            rung = next;
        }

        throw new InvalidOperationException("L'échelle ne s'arrête pas.");
    }

    [Theory]
    [InlineData(2.0, GraphicsRung.Splendid)]
    [InlineData(4.4, GraphicsRung.Fine)]
    [InlineData(9.0, GraphicsRung.Fine)]
    [InlineData(16.0, GraphicsRung.Balanced)]
    [InlineData(30.0, GraphicsRung.Light)]
    [InlineData(200.0, GraphicsRung.LightSmallest)]
    public void EachCard_FindsItsRung(double fine, GraphicsRung expected)
        => Assert.Equal(expected, Settle(r => fine * r switch
        {
            GraphicsRung.Splendid => 2.6,
            GraphicsRung.Fine => 1,
            GraphicsRung.Balanced => 0.6,
            GraphicsRung.Light => 0.3,
            GraphicsRung.LightSmaller => 0.18,
            _ => 0.12,
        }));

    [Fact]
    public void HopelessCard_StopsAtTheLightest() => Assert.Equal(GraphicsRung.LightSmallest, Settle(_ => 500));
}
