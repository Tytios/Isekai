using System;
using System.Numerics;
using Isekai.Simulation.Combat;
using Xunit;

namespace Isekai.Simulation.Tests;

public class ScreenEdgeTests
{
    private static readonly Vector2 Screen = new(1920, 1080), Corner = new(60, 200), Opposite = new(1860, 800);

    private static (Vector2 At, float Angle)? Mark(float x, float y, bool behind = false) => ScreenEdge.Mark(new Vector2(x, y), behind, Screen, Corner, Opposite);

    [Fact]
    public void Visible_HasNoMark() => Assert.Null(Mark(900, 500));

    [Fact]
    public void FarRight_SticksToTheRightEdge()
    {
        (Vector2 at, float angle) = Mark(4000, 500)!.Value;
        Assert.Equal(1860, at.X, 1f);
        Assert.Equal(500, at.Y, 1f);
        Assert.Equal(0, angle, 0.01f);
    }

    [Fact]
    public void Behind_PointsTheOtherWay() => Assert.Equal(60, Mark(4000, 500, behind: true)!.Value.At.X, 1f);

    [Fact]
    public void EveryDirection_StaysInTheFrame()
    {
        for (int i = 0; i < 60; i++)
        {
            float turn = i * MathF.Tau / 60;
            (Vector2 at, _) = Mark(960 + (MathF.Cos(turn) * 5000), 500 + (MathF.Sin(turn) * 5000))!.Value;
            Assert.InRange(at.X, Corner.X - 0.5f, Opposite.X + 0.5f);
            Assert.InRange(at.Y, Corner.Y - 0.5f, Opposite.Y + 0.5f);
        }
    }
}
