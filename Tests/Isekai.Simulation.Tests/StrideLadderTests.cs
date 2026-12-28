using System;
using Isekai.Simulation.Feel;
using Xunit;

namespace Isekai.Simulation.Tests;

public class StrideLadderTests
{
    private static readonly Stride[] Gaits =
    {
        new("walk", 1f, 1f, 1f),
        new("trot", 3f, 2.1f, 0.7f),
        new("trot", 4f, 2.1f, 0.7f),
        new("run", 5f, 3f, 0.6f),
    };

    [Fact]
    public void EachGaitIsPureAtItsOwnSpeed()
    {
        var ladder = new StrideLadder(Gaits);
        Assert.Equal(("walk", 0f, 0f), (ladder.At(1f).Lower, ladder.At(1f).Share, ladder.At(1f).Still));
        Assert.Equal("trot", ladder.At(3.01f).Lower);
        Assert.Equal(("trot", "trot"), (ladder.At(3.5f).Lower, ladder.At(3.5f).Upper));
        Assert.Equal(("run", 0f), (ladder.At(9f).Lower, ladder.At(9f).Share));
    }

    [Fact]
    public void HalfwayMixesBoth()
    {
        StrideMix mix = new StrideLadder(Gaits).At(2f);
        Assert.Equal(("walk", "trot"), (mix.Lower, mix.Upper));
        Assert.Equal(0.5f, mix.Share, 3);
        Assert.Equal(1.55f, mix.Length, 3);
    }

    [Fact]
    public void AlmostStoppedTheStepsShortenRatherThanDrag()
    {
        var ladder = new StrideLadder(Gaits);
        Assert.True(ladder.At(0.2f).Still > ladder.At(0.4f).Still);
        Assert.Equal(0f, ladder.At(0.6f).Still, 3);
        Assert.Equal(ladder.At(0.6f).Cadence(0.6f), ladder.At(0.3f).Cadence(0.3f), 3);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NothingJumpsWhenSpeedCreepsUp(bool brief)
    {
        var ladder = new StrideLadder(Gaits, brief);
        float Weight(string clip, float speed)
        {
            StrideMix mix = ladder.At(speed);
            return (mix.Lower == clip ? 1f - mix.Share : 0f) + (mix.Upper == clip ? mix.Share : 0f);
        }

        for (float speed = 0.1f; speed < 7f; speed += 0.01f)
        {
            foreach (string clip in new[] { "walk", "trot", "run" })
            {
                Assert.True(Math.Abs(Weight(clip, speed + 0.01f) - Weight(clip, speed)) < 0.06f, $"{clip} saute à {speed}");
            }

            Assert.True(Math.Abs(ladder.At(speed + 0.01f).Cadence(speed + 0.01f) - ladder.At(speed).Cadence(speed)) < 0.05f, $"cadence saute à {speed}");
        }
    }

    [Fact]
    public void SuddenStopStillGoesThroughEveryMix()
    {
        var ladder = new StrideLadder(Gaits, brief: true);
        float rung = ladder.RungAt(5f);
        for (int frame = 0; frame < 60; frame++)
        {
            float next = ladder.Climb(rung, 0f, 1f / 60f);
            Assert.True(rung - next < 0.08f);
            rung = next;
        }

        Assert.True(rung < 0f);
    }

    [Fact]
    public void FourLeggedBodiesCrossQuickly()
    {
        var ladder = new StrideLadder(Gaits, brief: true);
        Assert.Equal(0f, ladder.At(1.5f).Share, 3);
        Assert.Equal(("trot", 0f), (ladder.At(2.5f).Lower, ladder.At(2.5f).Share));
    }
}
