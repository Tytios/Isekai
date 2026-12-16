using Isekai.Simulation.Combat;
using Isekai.Simulation.Hex;
using Xunit;

namespace Isekai.Simulation.Tests;

public class DefenseTests
{
    private static (CombatSession Combat, Combatant Hero, Combatant Monster) Duel()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant monster = TestCards.Monster(new HexCoord(1, 0));
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, monster);
        combat.EndTurn(hero);
        return (combat, hero, monster);
    }

    [Theory]
    [InlineData(DefenseOutcome.Missed, 27)]
    [InlineData(DefenseOutcome.Parried, 28)]
    [InlineData(DefenseOutcome.Perfect, 30)]
    public void Defense_ReducesTheIncomingBite(DefenseOutcome outcome, int heroHpAfter)
    {
        (CombatSession combat, Combatant hero, Combatant monster) = Duel();

        combat.SetDefense(hero, outcome);
        Assert.True(combat.TryPlayCard(monster, TestCards.InHand(monster, TestCards.Bite), hero));

        // Morsure : 3 dégâts ; parade réussie : moitié arrondie (2 évités sur 3 → 1,5 arrondi à 2 gardés).
        Assert.Equal(heroHpAfter, hero.Hp);
        Assert.Equal(DefenseOutcome.None, hero.PendingDefense);
    }

    [Fact]
    public void PerfectDefense_CountersTheAttacker()
    {
        (CombatSession combat, Combatant hero, Combatant monster) = Duel();
        var events = TestCards.Record<DefenseResolvedEvent>(combat);

        combat.SetDefense(hero, DefenseOutcome.Perfect);
        combat.TryPlayCard(monster, TestCards.InHand(monster, TestCards.Bite), hero);

        Assert.Equal(12 - new CombatRules().PerfectCounterDamage, monster.Hp);
        DefenseResolvedEvent resolved = Assert.Single(events);
        Assert.Equal(3, resolved.Prevented);
    }

    [Fact]
    public void Defense_IsConsumedByTheFirstHitOnly()
    {
        (CombatSession combat, Combatant hero, Combatant monster) = Duel();

        combat.SetDefense(hero, DefenseOutcome.Perfect);
        combat.DealDamage(monster, hero, 3);
        combat.DealDamage(monster, hero, 3);

        Assert.Equal(27, hero.Hp);
    }

    [Fact]
    public void UnusedDefense_DoesNotCarryOverToALaterAttack()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant monster = TestCards.Monster(new HexCoord(1, 0), deck: TestCards.Spit);
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, monster);
        combat.EndTurn(hero);

        // Réaction prévue, mais la carte ne frappe pas (Crachat impose un statut) : elle disparaît avec la carte.
        combat.SetDefense(hero, DefenseOutcome.Perfect);
        Assert.True(combat.TryPlayCard(monster, TestCards.InHand(monster, TestCards.Spit), hero));
        Assert.Equal(DefenseOutcome.None, hero.PendingDefense);

        combat.DealDamage(monster, hero, 3);
        Assert.Equal(27, hero.Hp);
    }

    [Theory]
    [InlineData(0.0, false, DefenseOutcome.Perfect)]
    [InlineData(-0.04, false, DefenseOutcome.Perfect)]
    [InlineData(0.1, false, DefenseOutcome.Parried)]
    [InlineData(-0.2, false, DefenseOutcome.Missed)]
    [InlineData(-0.2, true, DefenseOutcome.Parried)]
    [InlineData(0.09, true, DefenseOutcome.Perfect)]
    public void Timing_IsGradedAroundTheImpact(double offset, bool wide, DefenseOutcome expected)
        => Assert.Equal(expected, DefenseTiming.Grade(offset, new DefenseTuning(), wide));

    [Fact]
    public void NoPress_IsAMiss_AndTheWindowCloses()
    {
        var tuning = new DefenseTuning();
        Assert.Equal(DefenseOutcome.Missed, DefenseTiming.Grade(null, tuning));
        Assert.False(DefenseTiming.IsClosed(0.1, tuning));
        Assert.True(DefenseTiming.IsClosed(0.2, tuning));
        Assert.False(DefenseTiming.IsClosed(0.2, tuning, wide: true));
    }
}
