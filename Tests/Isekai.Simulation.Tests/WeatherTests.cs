using System;
using System.Linq;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Town;
using Isekai.Simulation.World;
using Xunit;

namespace Isekai.Simulation.Tests;

public class WeatherTests
{
    private const double Hour = DayClock.DayLengthSeconds / 24;

    [Fact]
    public void TheFirstDayIsFine_AndTheSkyOnlyDependsOnSeedAndTime()
    {
        for (double at = 0; at < 20 * Hour; at += Hour)
        {
            Assert.Equal(WeatherKind.Clear, WeatherClock.At(42, at).Kind);
        }

        Assert.Equal(WeatherClock.At(42, 99_999), WeatherClock.At(42, 99_999));
    }

    [Fact]
    public void EachSeasonHasItsOwnSky()
    {
        var seen = Enumerable.Range(0, 24 * 28 * 20).Select(h => WeatherClock.At(7, h * Hour)).ToList();
        Assert.All(seen.Where(w => w.Kind == WeatherKind.Snow), w => Assert.Equal(Season.Winter, w.Season));
        Assert.DoesNotContain(seen, w => w is { Season: Season.Winter, Kind: WeatherKind.Storm });
        Assert.All(Enum.GetValues<WeatherKind>(), kind => Assert.Contains(seen, w => w.Kind == kind && (kind == WeatherKind.Clear || w.Strength >= 1f)));
        // Le beau temps reste le temps ordinaire.
        Assert.InRange(seen.Count(w => w.Kind == WeatherKind.Clear) / (double)seen.Count, 0.5, 0.8);
    }

    [Fact]
    public void WeatherComesAndGoesGradually_AndTheForecastIsTrue()
    {
        Weather before = WeatherClock.At(7, 0);
        for (double at = 0; at < 24 * 60 * Hour; at += Hour / 10)
        {
            Weather now = WeatherClock.At(7, at);
            Assert.True(now.Kind == before.Kind ? Math.Abs(now.Strength - before.Strength) < 0.2f : now.Strength < 0.2f && before.Strength < 0.2f, $"saut à {at / Hour:0.0} h");
            before = now;
        }

        (WeatherKind kind, double hours) = WeatherClock.Next(7, 40 * Hour) ?? throw new InvalidOperationException();
        Assert.Equal(kind, WeatherClock.At(7, (40 + hours + 0.5) * Hour).Kind);
    }

    [Fact]
    public void SnowPilesUp_ThenMelts()
    {
        double fell = Enumerable.Range(24 * 21, 24 * 7).Select(h => h * Hour).First(at => WeatherClock.At(7, at) is { Kind: WeatherKind.Snow, Strength: 1f });
        Assert.True(WeatherClock.SnowOnGround(7, fell + (3 * Hour)) > 0.3f);
        Assert.Equal(0f, WeatherClock.SnowOnGround(7, 10 * 24 * Hour));
    }

    [Fact]
    public void FogHidesTheHero_RainCoversTheSteps_SnowTires()
    {
        var wolf = new Senses(20f, 60f, 8f, 5f);
        Senses inFog = new Weather(WeatherKind.Fog, 1f, Season.Autumn).Dull(wolf);
        Assert.Equal((10f, 8f), (inFog.SightRange, inFog.HearingRange));
        Assert.True(new Weather(WeatherKind.Rain, 1f, Season.Spring).Dull(wolf).HearingRange < 6f);
        Assert.Equal(wolf, new Weather(WeatherKind.Fog, 0f, Season.Autumn).Dull(wolf));

        var stamina = new Stamina(new FatigueRules { ExplorationStepsPerPoint = 6 });
        Assert.Equal(3, Enumerable.Range(0, 12).Count(_ => stamina.WalkStep(new Weather(WeatherKind.Snow, 1f, Season.Winter).Effort)));
    }

    [Fact]
    public void Rain_KeepsFireFromSpreading()
    {
        CombatSession Fight(bool damp) => new(TestCards.OpenField(3), new[] { TestCards.Hero(new HexCoord(-2, 0)), TestCards.Monster(new HexCoord(2, 0)) }, new CombatRules { FireRounds = 3 }, new Isekai.Simulation.Common.SeededRandom(1)) { Wind = HexDirection.East, Damp = damp };
        CombatSession dry = Fight(false), wet = Fight(true);
        foreach (CombatSession fight in new[] { dry, wet })
        {
            fight.ChangeGround(HexCoord.Zero, GroundKind.Fire);
        }

        Assert.NotEmpty(dry.NextFires());
        Assert.Empty(wet.NextFires());
        Assert.Equal((3, 1), (dry.Ground.Patches[HexCoord.Zero].RoundsLeft, wet.Ground.Patches[HexCoord.Zero].RoundsLeft));
    }
}
