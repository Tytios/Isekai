using System.Collections.Generic;
using Isekai.Simulation.Progression;
using Xunit;

namespace Isekai.Simulation.Tests;

public class XpGaugeTests
{
    // Niveau 2 à 100 XP, 3 à 250, 4 (max) à 450.
    private static readonly IReadOnlyList<int> Thresholds = new[] { 100, 250, 450 };

    [Theory]
    [InlineData(0, 0f)]
    [InlineData(50, 0.5f)]
    [InlineData(100, 0f)]
    [InlineData(175, 0.5f)]
    [InlineData(450, 1f)]
    [InlineData(999, 1f)]
    public void Fill_IsProgressWithinCurrentLevel(int xp, float expected)
        => Assert.Equal(expected, XpGauge.Fill(xp, Thresholds), 3);

    [Fact]
    public void Segments_WithinOneLevel_IsSingleSegment()
    {
        IReadOnlyList<XpSegment> segments = XpGauge.Segments(20, 60, Thresholds);
        Assert.Equal(new[] { new XpSegment(1, 0.2f, 0.6f, false) }, segments);
    }

    [Fact]
    public void Segments_AcrossLevels_FillThenRestart()
    {
        IReadOnlyList<XpSegment> segments = XpGauge.Segments(80, 280, Thresholds);
        Assert.Equal(3, segments.Count);
        Assert.Equal(new XpSegment(1, 0.8f, 1f, true), segments[0]);
        Assert.Equal(new XpSegment(2, 0f, 1f, true), segments[1]);
        Assert.Equal(3, segments[2].Level);
        Assert.Equal(0.15f, segments[2].To, 3);
    }

    [Fact]
    public void Segments_ReachingMax_EndsFull()
    {
        IReadOnlyList<XpSegment> segments = XpGauge.Segments(440, 600, Thresholds);
        Assert.True(segments[0].LevelUp);
        Assert.Equal(new XpSegment(4, 0f, 1f, false), segments[^1]);
    }
}
