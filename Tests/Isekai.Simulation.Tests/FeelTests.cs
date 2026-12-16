using System;
using System.Linq;
using Isekai.Simulation.Feel;
using Xunit;

namespace Isekai.Simulation.Tests;

public class ImpactFeelTests
{
    private static readonly ImpactTuning Tuning = new();

    [Fact]
    public void NoDamage_NoImpact()
    {
        ImpactProfile profile = ImpactFeel.Of(0, 20, heavy: false, Tuning);
        Assert.Equal(0f, profile.Trauma);
        Assert.Equal(0, profile.Hitstop);
    }

    [Fact]
    public void BiggerShareOfHp_FeelsStronger()
    {
        ImpactProfile scratch = ImpactFeel.Of(1, 40, heavy: false, Tuning);
        ImpactProfile big = ImpactFeel.Of(12, 40, heavy: false, Tuning);
        Assert.True(big.Trauma > scratch.Trauma);
        Assert.True(big.Hitstop > scratch.Hitstop);
        Assert.True(big.TextScale > scratch.TextScale);
    }

    [Fact]
    public void Heavy_AddsWeight_AndStaysCapped()
    {
        ImpactProfile normal = ImpactFeel.Of(3, 40, heavy: false, Tuning);
        ImpactProfile heavy = ImpactFeel.Of(3, 40, heavy: true, Tuning);
        ImpactProfile huge = ImpactFeel.Of(500, 40, heavy: true, Tuning);
        Assert.True(heavy.Severity > normal.Severity);
        Assert.Equal(1f, huge.Severity);
        Assert.Equal(Tuning.MaxHitstop, huge.Hitstop, 6);
    }

    [Fact]
    public void ShakeScaleZero_DisablesShakeButKeepsHitstop()
    {
        ImpactProfile profile = ImpactFeel.Of(10, 20, heavy: false, Tuning with { ShakeScale = 0f });
        Assert.Equal(0f, profile.Trauma);
        Assert.True(profile.Hitstop > 0);
    }

    [Fact]
    public void Trauma_StacksCapsAndDecays()
    {
        var trauma = new Trauma { DecayPerSecond = 1f };
        trauma.Add(0.7f);
        trauma.Add(0.7f);
        Assert.Equal(1f, trauma.Value);
        Assert.Equal(1f, trauma.Shake);

        trauma.Decay(0.5);
        Assert.Equal(0.5f, trauma.Value, 4);
        Assert.Equal(0.25f, trauma.Shake, 4);

        trauma.Decay(10);
        Assert.Equal(0f, trauma.Value);
    }
}

public class SoundSynthTests
{
    [Theory]
    [InlineData(CombatSound.Swing)]
    [InlineData(CombatSound.Hit)]
    [InlineData(CombatSound.HeavyHit)]
    [InlineData(CombatSound.Squish)]
    [InlineData(CombatSound.Block)]
    [InlineData(CombatSound.Fall)]
    public void Sounds_AreShortNormalizedAndAudible(CombatSound sound)
    {
        float[] samples = SoundSynth.Make(sound);
        Assert.InRange(samples.Length, SoundSynth.SampleRate / 20, SoundSynth.SampleRate / 2);
        float peak = samples.Max(Math.Abs);
        Assert.InRange(peak, 0.85f, 0.91f);
        Assert.All(samples, s => Assert.False(float.IsNaN(s)));
    }

    [Fact]
    public void SameSeed_SameSound_OtherSeed_Variation()
    {
        Assert.Equal(SoundSynth.Make(CombatSound.Hit, 3), SoundSynth.Make(CombatSound.Hit, 3));
        Assert.NotEqual(SoundSynth.Make(CombatSound.Hit, 3), SoundSynth.Make(CombatSound.Hit, 4));
    }
}
