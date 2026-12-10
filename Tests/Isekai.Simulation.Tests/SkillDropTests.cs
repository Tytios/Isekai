using System.Collections.Generic;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Progression;
using Xunit;

namespace Isekai.Simulation.Tests;

public class SkillDropTests
{
    /// <summary>Hasard truqué : renvoie toujours la même valeur (bornée à l'intervalle demandé).</summary>
    private sealed class FixedRandom : IRandom
    {
        private readonly int _value;

        public FixedRandom(int value) => _value = value;

        public int Next(int minInclusive, int maxExclusive) => System.Math.Clamp(_value, minInclusive, maxExclusive - 1);
    }

    private static readonly SkillDrop[] Table = { new("monster", "howl", 0.05f), new("other", "spit", 1f) };

    private static HeroProgress NewHero() => new(new ProgressionRules(), 1, new[] { "strike" }, new[] { "strike" });

    private static (CombatSession Combat, Combatant Hero) WonCombat()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant monster = TestCards.Monster(new HexCoord(1, 0), hp: 4);
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, monster);
        Assert.True(combat.TryPlayCard(hero, TestCards.InHand(hero, TestCards.Strike), monster));
        Assert.Equal(CombatOutcome.Victory, combat.Outcome);
        return (combat, hero);
    }

    [Fact]
    public void Drop_FollowsChance_AndOnlyFromKilledMonsterType()
    {
        (CombatSession combat, Combatant hero) = WonCombat();

        HeroProgress lucky = NewHero();
        Assert.Equal(new[] { "howl" }, SkillDrops.Roll(combat, hero, Table, lucky, new FixedRandom(499)));
        Assert.Contains("howl", lucky.Collection);
        Assert.DoesNotContain("howl", lucky.Deck);

        HeroProgress unlucky = NewHero();
        Assert.Empty(SkillDrops.Roll(combat, hero, Table, unlucky, new FixedRandom(500)));
        Assert.DoesNotContain("spit", unlucky.Collection);
    }

    [Fact]
    public void Drop_NeverGivesAnOwnedCardTwice()
    {
        (CombatSession combat, Combatant hero) = WonCombat();
        HeroProgress progress = NewHero();
        Assert.True(progress.TryAddToCollection("howl"));
        Assert.False(progress.TryAddToCollection("howl"));

        Assert.Empty(SkillDrops.Roll(combat, hero, Table, progress, new FixedRandom(0)));
    }

    [Fact]
    public void NoDrop_WhenMonsterSurvivesOrHeroLoses()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant monster = TestCards.Monster(new HexCoord(1, 0), hp: 30);
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, monster);

        Assert.Empty(SkillDrops.Roll(combat, hero, new List<SkillDrop>(Table), NewHero(), new FixedRandom(0)));
    }
}
