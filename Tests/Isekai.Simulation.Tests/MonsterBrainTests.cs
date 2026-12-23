using Isekai.Simulation.AI;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Hex;
using Xunit;

namespace Isekai.Simulation.Tests;

public class MonsterBrainTests
{
    [Fact]
    public void Monster_ApproachesAndBites_InOneTurn()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant wolf = TestCards.Monster(new HexCoord(5, 0));
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, wolf);
        combat.EndTurn(hero);

        MonsterBrain.PlayTurn(combat, wolf);

        Assert.Equal(1, wolf.Position.DistanceTo(hero.Position));
        Assert.Equal(27, hero.Hp);
        Assert.Same(hero, combat.Current);
    }

    [Fact]
    public void Slime_PrefersSpitting_WhenHeroHasNoSpitYet()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        var profile = new AiProfile { StatusPreference = 10 };
        Combatant slime = TestCards.Monster(new HexCoord(1, 0), ai: profile, deck: new[] { TestCards.Bite, TestCards.Spit });
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, slime);
        combat.EndTurn(hero);

        CombatDecision first = MonsterBrain.Decide(combat, slime);

        Assert.Equal(CombatDecisionKind.PlayCard, first.Kind);
        Assert.Same(TestCards.Spit, first.Card!.Definition);
    }

    [Fact]
    public void WoundedCautiousMonster_RunsToAnExitAndFlees()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        var cautious = new AiProfile { FleeHealthRatio = 0.5f };
        Combatant wolf = TestCards.Monster(new HexCoord(2, 0), hp: 10, ai: cautious);
        CombatSession combat = TestCards.Start(TestCards.OpenField(3), hero, wolf);
        combat.DealDamage(hero, wolf, 6);
        combat.EndTurn(hero);

        MonsterBrain.PlayTurn(combat, wolf);
        Assert.True(wolf.IsFleeing);

        combat.EndTurn(hero);
        Assert.True(wolf.HasFled);
        Assert.Equal(CombatOutcome.Victory, combat.Outcome);
    }

    [Fact]
    public void Monster_StepsOutOfAVisiblePreparedStrike()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant wolf = TestCards.Monster(new HexCoord(1, 0), hp: 30, ai: new AiProfile { Instinct = true });
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, wolf);
        combat.TryPlayCard(hero, TestCards.InHand(hero, TestCards.PreparedBlow), wolf);
        combat.EndTurn(hero);

        CombatDecision decision = MonsterBrain.Decide(combat, wolf);

        Assert.Equal(CombatDecisionKind.Move, decision.Kind);
        Assert.True(decision.Destination.DistanceTo(hero.Position) > 1);
    }

    [Fact]
    public void PlayTurn_AlwaysEndsTheTurn()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant monster = TestCards.Monster(new HexCoord(5, -5));
        HexMap map = TestCards.OpenField();
        CombatSession combat = TestCards.Start(map, hero, monster);
        combat.EndTurn(hero);

        MonsterBrain.PlayTurn(combat, monster);

        Assert.Same(hero, combat.Current);
    }
}
