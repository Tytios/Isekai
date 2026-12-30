using Isekai.Simulation.Hex;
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

    /// <summary>Le premier qui se lance joue le premier.</summary>
    [Theory]
    [InlineData(false, false, true)]
    [InlineData(true, false, false)]
    [InlineData(true, true, true)]
    public void WhoeverChargesFirst_PlaysFirst(bool hunted, bool heroChargedFirst, bool expected)
        => Assert.Equal(expected, Stalking.HeroStrikesFirst(hunted, heroChargedFirst));

    /// <summary>
    /// S'approcher dans le dos, tout droit, jusqu'à portée de frappe. Accroupi : un bandit ne se doute de rien, un loup
    /// frémit, et l'alpha de sa meute est à la limite du possible. Debout, le loup se retourne.
    /// </summary>
    [Fact]
    public void Beasts_AreMuchHarderToSurpriseThanMen()
    {
        var bandit = new Senses(14f, 65f, 4f);
        var wolf = new Senses(15f, 62f, 5f, SmellRange: 6f);
        Awareness man = Creep(bandit, HeroPace.Crouching), beast = Creep(wolf, HeroPace.Crouching), alpha = Creep(wolf.Sharpened(Stalking.AlphaSenses), HeroPace.Crouching);
        Assert.Equal(0f, man.Level);
        Assert.False(beast.Alerted);
        Assert.InRange(beast.Level, 0.45f, 0.75f);
        Assert.True(alpha.Level > beast.Level + 0.1f);
        Assert.True(Creep(wolf, HeroPace.Walking).Level > beast.Level);
        Assert.True(Creep(wolf, HeroPace.Sprinting).Alerted);
        Assert.False(Creep(bandit.Asleep(), HeroPace.Walking).Alerted);
    }

    private static Awareness Creep(Senses senses, HeroPace pace)
    {
        const float dt = 1f / 60f;
        float speed = 4.2f * (pace == HeroPace.Crouching ? Stalking.CrouchSpeed : pace == HeroPace.Sprinting ? 1.7f : 1f);
        var awareness = new Awareness();
        for (float distance = 15f; distance > 2.6f; distance -= speed * dt)
        {
            awareness.Tick(Stalking.NoticeRate(senses, distance, 180f, pace, true), dt, 4f);
        }

        return awareness;
    }

    [Fact]
    public void Crouching_ShrinksSight_AndHidingEvenMore()
    {
        float Rate(HeroPace pace, float distance) => Stalking.NoticeRate(Doe, distance, 0f, pace, true);
        Assert.True(Rate(HeroPace.Walking, 12f) > 0f);
        Assert.Equal(0f, Rate(HeroPace.Crouching, 12f));
        Assert.True(Rate(HeroPace.Hiding, 6f) < Rate(HeroPace.Crouching, 6f));
        Assert.True(Rate(HeroPace.Crouching, 6f) < Rate(HeroPace.Walking, 6f));
    }

    [Fact]
    public void Suspicious_ListensBeforeTurning()
    {
        var awareness = new Awareness();
        awareness.Tick(1f, 0.5f, 3f);
        Assert.True(awareness.Suspicious);
        Assert.False(awareness.Searching);
        awareness.Tick(1f, 0.3f, 3f);
        Assert.True(awareness.Searching);
    }

    [Theory]
    [InlineData(HeroPace.Crouching, false, true)]
    [InlineData(HeroPace.Hiding, false, true)]
    [InlineData(HeroPace.Walking, false, false)]
    [InlineData(HeroPace.Crouching, true, false)]
    public void SneakAttack_NeedsToBeLowAndUnseen(HeroPace pace, bool alerted, bool expected)
        => Assert.Equal(expected, Stalking.IsSneakAttack(pace, alerted));

    [Theory]
    [InlineData(6.0f, true, 3)] // un loup sous les arbres : à un bond
    [InlineData(6.0f, false, 4)]
    [InlineData(5.4f, false, 5)]
    [InlineData(3.2f, false, 6)] // un golem, en plaine
    public void Ambushes_StartCloserWithFastBeastsAndCover(float speed, bool closed, int expected)
    {
        Assert.Equal(expected, CombatArenaGenerator.Opening(speed, closed));
        (HexCoord hero, HexCoord monster) = CombatArenaGenerator.StartCells(HexDirection.East, 1, 5, expected);
        Assert.Equal(expected, hero.DistanceTo(monster));
    }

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

    /// <summary>Courir au loin l'intrigue tout de suite, mais ne dit pas encore qui court.</summary>
    [Fact]
    public void DistantRunning_MakesItWonder_NotCharge()
    {
        var goblin = new Senses(13f, 60f, 4f);
        Perception far = Stalking.Perceive(goblin, 8f, 180f, HeroPace.Sprinting, true);
        Assert.False(far.Seen);
        Assert.True(far.Loudness > 0f);
        var awareness = new Awareness();
        awareness.Tick(far.Rate, 0.3f, 4f, far.Ceiling);
        Assert.True(awareness.Suspicious);
        for (int i = 0; i < 20; i++)
        {
            awareness.Tick(far.Rate, 0.3f, 4f, far.Ceiling);
        }

        Assert.False(awareness.Alerted);
        Perception close = Stalking.Perceive(goblin, 2f, 180f, HeroPace.Sprinting, true);
        Assert.Equal(1f, close.Ceiling);
        Assert.True(awareness.Tick(close.Rate, 0.3f, 4f, close.Ceiling));
    }

    /// <summary>Chez elle, dans son dos : elle s'en doute vite et vient voir, mais ne charge pas sans l'avoir vu.</summary>
    [Fact]
    public void AtHome_ItGuesses_ButHasToSee()
    {
        var goblin = new Senses(13f, 60f, 4f);
        Perception behind = Stalking.Perceive(goblin, 5f, 180f, HeroPace.Walking, true);
        Perception hunch = Stalking.Hunch(behind, Stalking.Perceive(goblin, 5f, 0f, HeroPace.Walking, true));
        var awareness = new Awareness();
        for (int i = 0; i < 40; i++)
        {
            Assert.False(awareness.Tick(hunch.Rate, 0.1f, 4f, hunch.Ceiling));
        }

        Assert.True(awareness.Searching && hunch.Loudness > 0f);
        Assert.Equal(behind, Stalking.Hunch(behind, Stalking.Perceive(goblin, 40f, 0f, HeroPace.Walking, true)));
        Assert.True(Stalking.IsAlone(8f, 5.5f, false));
        Assert.False(Stalking.IsAlone(8f, 5.5f, true) || Stalking.IsAlone(6f, 5.5f, false));
    }

    [Fact]
    public void Chase_HasALimit_LongerForTheStubborn()
    {
        Assert.InRange(Stalking.ChaseRange(4f, alpha: false), 40f, 50f);
        Assert.True(Stalking.ChaseRange(15f, false) > Stalking.ChaseRange(4f, false));
        Assert.True(Stalking.ChaseRange(4f, true) > Stalking.ChaseRange(4f, false));
    }
}
