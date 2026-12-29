using System.Linq;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Hex;
using Xunit;

namespace Isekai.Simulation.Tests;

public class CombatSessionTests
{
    [Fact]
    public void Start_GivesTurnToFirstCombatant_WithFullDecisionPoints()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant monster = TestCards.Monster(new HexCoord(3, 0));

        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, monster);

        Assert.Same(hero, combat.Current);
        Assert.Equal(10, hero.DecisionPoints);
        Assert.Equal(3, hero.Cards.Hand.Count);
    }

    [Fact]
    public void Moving_SpendsSteps_AndNeverDecisionPoints()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, TestCards.Monster(new HexCoord(-4, 0)));

        Assert.True(combat.TryMove(hero, new HexCoord(1, 0)));
        Assert.Equal((10, 2), (hero.DecisionPoints, hero.StepsLeft));

        // On peut repartir plus loin, mais pas au-delà de trois pas.
        Assert.False(combat.TryMove(hero, new HexCoord(4, 0)));
        Assert.True(combat.TryMove(hero, new HexCoord(3, 0)));
        Assert.Equal((10, 0), (hero.DecisionPoints, hero.StepsLeft));
        Assert.False(combat.TryMove(hero, new HexCoord(2, 0)));
    }

    [Fact]
    public void Moving_IsRefused_WhenTooFarOrOccupied()
    {
        Combatant hero = TestCards.Hero(new HexCoord(-12, 0));
        Combatant monster = TestCards.Monster(new HexCoord(-11, 0));
        CombatSession combat = TestCards.Start(TestCards.OpenField(12), hero, monster);

        Assert.Equal(3, combat.MaxSteps(hero));
        Assert.False(combat.TryMove(hero, new HexCoord(-11, 0)));
        Assert.False(combat.TryMove(hero, new HexCoord(-8, 0))); // trop loin
        Assert.Equal(10, hero.DecisionPoints);
    }

    [Fact]
    public void SpitInHand_HalvesTheSteps_UntilPlayed()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant slime = TestCards.Monster(new HexCoord(2, 0), deck: TestCards.Spit);
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, slime);
        combat.EndTurn(hero);
        Assert.True(combat.TryPlayCard(slime, TestCards.InHand(slime, TestCards.Spit), hero));
        combat.EndTurn(slime);

        Assert.True(hero.Cards.HandContains("spit_status"));
        Assert.Equal(1, combat.MaxSteps(hero));

        Assert.True(combat.TryPlayCard(hero, TestCards.InHand(hero, TestCards.SpitStatus), null));
        Assert.Equal(8, hero.DecisionPoints);
        Assert.Equal(3, combat.MaxSteps(hero));
        Assert.Single(hero.Cards.Exhausted);
    }

    [Fact]
    public void PlayingAttack_SpendsPoints_AndDealsDamage()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant monster = TestCards.Monster(new HexCoord(1, 0));
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, monster);

        Assert.True(combat.TryPlayCard(hero, TestCards.InHand(hero, TestCards.Strike), monster));

        Assert.Equal(6, hero.DecisionPoints);
        Assert.Equal(8, monster.Hp);
        Assert.Single(hero.Cards.Discard);
    }

    [Fact]
    public void Attack_IsRefused_OutOfRangeOrWithoutPoints()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero, TestCards.Strike, TestCards.Strike, TestCards.Strike);
        Combatant monster = TestCards.Monster(new HexCoord(2, 0));
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, monster);

        Assert.False(combat.TryPlayCard(hero, hero.Cards.Hand[0], monster));

        combat.TryMove(hero, new HexCoord(1, 0));
        Assert.True(combat.TryPlayCard(hero, hero.Cards.Hand[0], monster));
        Assert.True(combat.TryPlayCard(hero, hero.Cards.Hand[0], monster));
        Assert.Equal(2, hero.DecisionPoints);
        Assert.False(combat.CanPlay(hero, hero.Cards.Hand[0]));
    }

    [Fact]
    public void RangedAttack_NeedsLineOfSight()
    {
        HexMap map = TestCards.OpenField();
        map[new HexCoord(1, 0)] = new HexCell(HexTerrain.Grass, HexFeature.Trees);
        Combatant slime = TestCards.Monster(HexCoord.Zero, deck: TestCards.Spit);
        Combatant hero = TestCards.Hero(new HexCoord(2, 0));
        CombatSession combat = TestCards.Start(map, slime, hero);

        Assert.Empty(combat.ValidTargets(slime, TestCards.InHand(slime, TestCards.Spit)));
    }

    [Fact]
    public void Block_AbsorbsDamage_AndExpiresAtOwnTurn()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant monster = TestCards.Monster(new HexCoord(1, 0));
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, monster);

        combat.TryPlayCard(hero, TestCards.InHand(hero, TestCards.Parry), null);
        combat.EndTurn(hero);
        combat.TryPlayCard(monster, TestCards.InHand(monster, TestCards.Bite), hero);

        Assert.Equal(30, hero.Hp);
        Assert.Equal(2, hero.Block);

        combat.EndTurn(monster);
        Assert.Equal(0, hero.Block);
    }

    [Fact]
    public void PreparedStrike_HitsNextTurnIfStillInRange()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant monster = TestCards.Monster(new HexCoord(1, 0), hp: 30);
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, monster);

        combat.TryPlayCard(hero, TestCards.InHand(hero, TestCards.PreparedBlow), monster);
        combat.EndTurn(hero);
        Assert.Same(monster, combat.Current);
        Assert.Equal(30, monster.Hp);

        combat.EndTurn(monster);
        Assert.Equal(20, monster.Hp);
    }

    [Fact]
    public void PreparedStrike_LeavesTheOtherPointsUsable()
    {
        // 10 PD : le coup préparé (6), puis un coup droit (4) dans le même tour.
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant monster = TestCards.Monster(new HexCoord(1, 0), hp: 30);
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, monster);

        Assert.True(combat.TryPlayCard(hero, TestCards.InHand(hero, TestCards.PreparedBlow), monster));
        Assert.Same(hero, combat.Current);
        Assert.Equal(4, hero.DecisionPoints);
        Assert.True(combat.TryPlayCard(hero, TestCards.InHand(hero, TestCards.Strike), monster));
        Assert.Equal(26, monster.Hp);
    }

    [Fact]
    public void OnlyOneStrike_CanBePreparedAtATime()
    {
        Combatant hero = new(1, "Héros", "hero", Team.Players, 1, 30, 12, HexCoord.Zero, new[] { TestCards.PreparedBlow, TestCards.PreparedBlow }, new Common.SeededRandom(1));
        Combatant monster = TestCards.Monster(new HexCoord(1, 0), hp: 30);
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, monster);

        Assert.True(combat.TryPlayCard(hero, TestCards.InHand(hero, TestCards.PreparedBlow), monster));
        Assert.False(combat.TryPlayCard(hero, TestCards.InHand(hero, TestCards.PreparedBlow), monster));
        Assert.Equal(6, hero.DecisionPoints);
    }

    [Fact]
    public void PreparedStrike_Misses_IfTargetMovedAway()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant monster = TestCards.Monster(new HexCoord(1, 0), hp: 30);
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, monster);
        var resolved = TestCards.Record<PreparedStrikeResolvedEvent>(combat);

        combat.TryPlayCard(hero, TestCards.InHand(hero, TestCards.PreparedBlow), monster);
        combat.EndTurn(hero);
        combat.TryMove(monster, new HexCoord(3, 0));
        combat.EndTurn(monster);

        Assert.Equal(30, monster.Hp);
        Assert.False(Assert.Single(resolved).Hit);
    }

    [Fact]
    public void Morale_BoostsTheStronger_AndIsCapped()
    {
        var rules = new CombatRules();
        Assert.Equal(0.15f, rules.Morale(4, 1), 3);
        Assert.Equal(0.3f, rules.Morale(20, 1), 3);
        Assert.Equal(-0.3f, rules.Morale(1, 20), 3);

        Combatant hero = new(1, "Héros", "hero", Team.Players, 10, 30, 10, HexCoord.Zero, new[] { TestCards.Strike }, new Common.SeededRandom(1));
        Combatant slime = TestCards.Monster(new HexCoord(1, 0), level: 1, hp: 20);
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, slime);

        Assert.Equal(13, hero.DecisionPoints); // 10 PD + 30 %
        combat.TryPlayCard(hero, TestCards.InHand(hero, TestCards.Strike), slime);
        Assert.Equal(15, slime.Hp); // 4 × 1,3 = 5,2 → 5
    }

    [Fact]
    public void FearInHand_MakesAttacksCostMore()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero, TestCards.Strike, TestCards.FearStatus);
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, TestCards.Monster(new HexCoord(1, 0)));

        Assert.Equal(5, combat.CardCost(hero, TestCards.InHand(hero, TestCards.Strike)));
        Assert.Equal(1, combat.CardCost(hero, TestCards.InHand(hero, TestCards.FearStatus)));
    }

    [Fact]
    public void VenomInHand_HurtsAtTurnStart()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero, TestCards.Strike, TestCards.VenomStatus);
        Combatant monster = TestCards.Monster(new HexCoord(3, 0));
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, monster);

        Assert.Equal(28, hero.Hp);
    }

    [Fact]
    public void Flee_Succeeds_WhenNotHit()
    {
        Combatant hero = TestCards.Hero(new HexCoord(3, 0));
        Combatant monster = TestCards.Monster(new HexCoord(-3, 0));
        CombatSession combat = TestCards.Start(TestCards.OpenField(3), hero, monster);

        int points = hero.DecisionPoints;
        Assert.True(combat.TryFlee(hero));
        Assert.Equal(points - CombatSession.FleeCost, hero.DecisionPoints);
        Assert.Same(hero, combat.Current);
        Assert.False(combat.TryFlee(hero));
        combat.EndTurn(hero);
        combat.EndTurn(monster);

        Assert.True(hero.HasFled);
        Assert.Equal(CombatOutcome.Fled, combat.Outcome);
    }

    [Fact]
    public void Flee_IsLost_WhenTheRunawayLeavesTheExit()
    {
        Combatant hero = TestCards.Hero(new HexCoord(3, 0));
        Combatant monster = TestCards.Monster(new HexCoord(-3, 0));
        CombatSession combat = TestCards.Start(TestCards.OpenField(3), hero, monster);
        Assert.True(combat.TryFlee(hero));
        Assert.True(combat.TryMove(hero, new HexCoord(2, 0)));
        combat.EndTurn(hero);
        combat.EndTurn(monster);

        Assert.False(hero.HasFled);
        Assert.Same(hero, combat.Current);
    }

    [Fact]
    public void Flee_IsRefused_WithoutEnoughPoints()
    {
        var hero = new Combatant(1, "Héros", "hero", Team.Players, 1, 30, CombatSession.FleeCost - 1, new HexCoord(3, 0), new[] { TestCards.Strike }, new Isekai.Simulation.Common.SeededRandom(1));
        CombatSession combat = TestCards.Start(TestCards.OpenField(3), hero, TestCards.Monster(new HexCoord(-3, 0)));
        Assert.False(combat.TryFlee(hero));
    }

    [Fact]
    public void Flee_IsRefused_AwayFromExits_AndFails_WhenHit()
    {
        Combatant hero = TestCards.Hero(new HexCoord(2, 0));
        Combatant monster = TestCards.Monster(new HexCoord(1, 0));
        CombatSession combat = TestCards.Start(TestCards.OpenField(3), hero, monster);
        Assert.False(combat.TryFlee(hero));

        combat.TryMove(hero, new HexCoord(3, 0));
        Assert.True(combat.TryFlee(hero));
        combat.EndTurn(hero);
        combat.TryMove(monster, new HexCoord(2, 0));
        combat.TryPlayCard(monster, TestCards.InHand(monster, TestCards.Bite), hero);
        combat.EndTurn(monster);

        Assert.False(hero.HasFled);
        Assert.Same(hero, combat.Current);
        Assert.Equal(CombatOutcome.Ongoing, combat.Outcome);
    }

    [Fact]
    public void KillingLastMonster_WinsTheCombat()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant monster = TestCards.Monster(new HexCoord(1, 0), hp: 4);
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, monster);
        var ended = TestCards.Record<CombatEndedEvent>(combat);

        combat.TryPlayCard(hero, TestCards.InHand(hero, TestCards.Strike), monster);

        Assert.False(monster.IsAlive);
        Assert.Equal(CombatOutcome.Victory, combat.Outcome);
        Assert.Equal(CombatOutcome.Victory, Assert.Single(ended).Outcome);
        Assert.False(combat.EndTurn(hero));
    }

    [Fact]
    public void Combatant_CanEnterCombatAlreadyWounded()
    {
        var wounded = new Combatant(3, "Loup", "wolf", Team.Monsters, 3, 18, 10, HexCoord.Zero, new[] { TestCards.Bite }, new Common.SeededRandom(1), currentHp: 7);
        Assert.Equal(7, wounded.Hp);
        Assert.Equal(18, wounded.MaxHp);
    }

    [Fact]
    public void ActionsOutOfTurn_AreRefused()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant monster = TestCards.Monster(new HexCoord(1, 0));
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, monster);

        Assert.False(combat.TryMove(monster, new HexCoord(2, 0)));
        Assert.False(combat.TryPlayCard(monster, monster.Cards.Hand.First(), hero));
        Assert.False(combat.EndTurn(monster));
    }

    [Fact]
    public void LeaderDeath_BreaksThePackMorale_AndTheSurvivorWantsToFlee()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        var wary = new AiProfile { FleeHealthRatio = 0.2f };
        var leader = new Combatant(2, "Chef", "wolf", Team.Monsters, 1, 4, 10, new HexCoord(1, 0), new[] { TestCards.Bite }, new Common.SeededRandom(2), wary) { IsLeader = true };
        var follower = new Combatant(3, "Loup", "wolf", Team.Monsters, 1, 20, 10, new HexCoord(-3, 0), new[] { TestCards.Bite }, new Common.SeededRandom(3), wary);
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, leader, follower);
        var changes = TestCards.Record<MoraleChangedEvent>(combat);

        Assert.Equal(0f, combat.MoraleOf(follower));
        Assert.True(combat.TryPlayCard(hero, TestCards.InHand(hero, TestCards.Strike), leader));

        Assert.False(leader.IsAlive);
        Assert.True(combat.MoraleBroken(follower));
        Assert.True(combat.MoraleOf(hero) > 0f);
        Assert.Contains(changes, e => e.Combatant == follower && e.Change < 0f);
        Assert.Equal(AI.MonsterIntentKind.Flee, AI.MonsterBrain.Intent(combat, follower).Kind);
    }

    [Fact]
    public void FallingUnderLowHealth_ShakesTheCombatantOnce()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant monster = TestCards.Monster(new HexCoord(1, 0), hp: 10);
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, monster);

        combat.TryPlayCard(hero, TestCards.InHand(hero, TestCards.Strike), monster);
        Assert.False(monster.IsShaken);
        combat.EndTurn(hero);
        combat.EndTurn(monster);
        combat.TryPlayCard(hero, TestCards.InHand(hero, TestCards.Strike), monster);

        Assert.True(monster.IsShaken);
        Assert.Equal(-new CombatRules().LowHealthMorale, monster.MoraleShift, 3);
    }
}
