using Isekai.Simulation.Progression;
using Isekai.Simulation.World;
using Xunit;

namespace Isekai.Simulation.Tests;

public class StalkingTests
{
    private static readonly Senses Doe = new(16f, 75f, 3.5f);

    [Fact]
    public void Sight_HasABlindSpot()
    {
        Assert.True(Stalking.NoticeRate(Doe, 8f, 10f, HeroPace.Walking, clearSight: true) > 0f);
        Assert.Equal(0f, Stalking.NoticeRate(Doe, 8f, 170f, HeroPace.Walking, clearSight: true));
        Assert.Equal(0f, Stalking.NoticeRate(Doe, 8f, 10f, HeroPace.Walking, clearSight: false));
        Assert.Equal(0f, Stalking.NoticeRate(Doe, 17f, 10f, HeroPace.Walking, clearSight: true));
    }

    [Fact]
    public void Sprinting_IsHeardFromBehind_WalkingMuchLess()
    {
        Assert.True(Stalking.NoticeRate(Doe, 8f, 180f, HeroPace.Sprinting, true) > 0f);
        Assert.Equal(0f, Stalking.NoticeRate(Doe, 8f, 180f, HeroPace.Walking, true));
        Assert.Equal(0f, Stalking.NoticeRate(Doe, 1f, 180f, HeroPace.Still, true));
    }

    [Fact]
    public void Night_ShortensSight()
    {
        Assert.True(Stalking.NoticeRate(Doe, 13f, 0f, HeroPace.Walking, true, darkness: 0f) > 0f);
        Assert.Equal(0f, Stalking.NoticeRate(Doe, 13f, 0f, HeroPace.Walking, true, darkness: 1f));
    }

    /// <summary>Le cœur du jeu d'approche : une marche dans l'angle mort réussit, une course non.</summary>
    [Theory]
    [InlineData(HeroPace.Walking, 4.2f, 180f, true)]
    [InlineData(HeroPace.Sprinting, 7.1f, 180f, false)]
    [InlineData(HeroPace.Walking, 4.2f, 0f, false)]
    public void Approach_SucceedsOnlyQuietlyFromBehind(HeroPace pace, float speed, float angle, bool reaches)
    {
        var awareness = new Awareness();
        const float dt = 1f / 60f;
        for (float distance = 15f; distance > 1.7f; distance -= speed * dt)
        {
            awareness.Tick(Stalking.NoticeRate(Doe, distance, angle, pace, true), dt, 3f);
        }

        Assert.Equal(!reaches, awareness.Alerted);
    }

    [Fact]
    public void Awareness_AlertsOnce_ThenForgetsAfterItsMemory()
    {
        var awareness = new Awareness();
        Assert.False(awareness.Tick(1f, 0.5f, 3f));
        Assert.True(awareness.Suspicious);
        Assert.True(awareness.Tick(1f, 0.6f, 3f));
        Assert.False(awareness.Tick(1f, 0.6f, 3f));
        awareness.Tick(0f, 2f, 3f);
        Assert.True(awareness.Alerted);
        awareness.Tick(0f, 1.1f, 3f);
        Assert.False(awareness.Alerted);
        Assert.True(awareness.Suspicious);
        awareness.Tick(0f, 5f, 3f);
        Assert.Equal(0f, awareness.Level);
    }

    [Theory]
    [InlineData(false, HeroPace.Still, 180f, true)]
    [InlineData(true, HeroPace.Still, 0f, false)]
    [InlineData(true, HeroPace.Sprinting, 170f, false)]
    [InlineData(true, HeroPace.Walking, 20f, true)]
    public void HeroStrikesFirst_UnlessCaughtFromBehind(bool hunted, HeroPace pace, float angle, bool expected)
        => Assert.Equal(expected, Stalking.HeroStrikesFirst(hunted, pace, angle));

    [Fact]
    public void Breath_RunsOut_ThenMustRecoverBeforeRestarting()
    {
        var stamina = new Stamina(new FatigueRules());
        var breath = new Breath(new SprintRules { Seconds = 6f, RecoverySeconds = 8f, RestartAt = 0.35f });
        float ran = 0f;
        while (breath.Tick(true, 0.1f, stamina))
        {
            ran += 0.1f;
        }

        Assert.InRange(ran, 5.8f, 6.3f);
        Assert.True(breath.Winded);
        Assert.False(breath.Tick(true, 1f, stamina));
        Assert.True(stamina.Current < stamina.Max);
        breath.Tick(false, 2f, stamina);
        Assert.False(breath.Winded);
        Assert.True(breath.Tick(true, 0.1f, stamina));
    }

    [Fact]
    public void Breath_IsShorterWhenWeary_AndGoneWhenExhausted()
    {
        var rules = new FatigueRules();
        var weary = new Breath(new SprintRules { Seconds = 6f });
        weary.Tick(true, 3f, new Stamina(rules, 20));
        Assert.True(weary.Winded);
        Assert.False(new Breath(new SprintRules()).Tick(true, 0.1f, new Stamina(rules, 0)));
    }
}
