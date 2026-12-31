using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.AI;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Network;
using Isekai.Simulation.World;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>Combats avec un but : vagues, voleur, tenir, protéger, rituel.</summary>
public class FightGoalTests
{
    private static Combatant Foe(int id, HexCoord at, int hp = 12, AiProfile? ai = null)
        => new(id, $"Monstre {id}", "monster", Team.Monsters, 1, hp, 10, at, new[] { TestCards.Bite }, new SeededRandom(id), ai ?? new AiProfile());

    private static CombatSession Begin(FightGoal goal, Combatant[] fighters, params Combatant[][] waves)
    {
        var combat = new CombatSession(TestCards.OpenField(), fighters, new CombatRules(), new SeededRandom(7)) { Goal = goal, Waves = waves };
        combat.Start();
        return combat;
    }

    /// <summary>Tout le monde passe son tour jusqu'au début du suivant.</summary>
    private static void PassRound(CombatSession combat)
    {
        int round = combat.Round;
        while (combat.Round == round && !combat.IsOver)
        {
            combat.EndTurn(combat.Current!);
        }
    }

    [Fact]
    public void Waves_ComeWhenTheFieldIsClear_AndVictoryWaitsForTheLast()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero), first = Foe(2, new HexCoord(1, 0), hp: 1), second = Foe(200, HexCoord.Zero), third = Foe(201, HexCoord.Zero);
        CombatSession combat = Begin(new FightGoal(FightGoalKind.Waves), new[] { hero, first }, new[] { second, third });
        List<WaveArrivedEvent> arrivals = TestCards.Record<WaveArrivedEvent>(combat);
        combat.DealDamage(hero, first, 5);
        Assert.False(combat.IsOver);
        combat.EndTurn(hero);
        Assert.Single(arrivals);
        Assert.Equal((2, 2), (arrivals[0].Number, arrivals[0].Total));
        Assert.Equal(4, combat.Combatants.Count);
        Assert.All(new[] { second, third }, c => Assert.Contains(c.Position, combat.ExitCells));
        Assert.NotEqual(second.Position, third.Position);
        combat.DealDamage(hero, second, 50);
        combat.DealDamage(hero, third, 50);
        Assert.Equal((CombatOutcome.Victory, FightGoalState.Reached), (combat.Outcome, combat.GoalState));
    }

    [Fact]
    public void AClearedWave_LetsTheHeroBreathe()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero), first = Foe(2, new HexCoord(1, 0), hp: 1);
        CombatSession combat = Begin(new FightGoal(FightGoalKind.Waves), new[] { hero, first }, new[] { Foe(200, HexCoord.Zero) });
        combat.DealDamage(first, hero, 15);
        int hurt = hero.Hp;
        combat.DealDamage(hero, first, 5);
        combat.EndTurn(hero);
        Assert.True(hero.Hp > hurt);
    }

    [Fact]
    public void Holding_EndsTheFight_WithoutKillingAnyone()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero), foe = Foe(2, new HexCoord(5, 0), hp: 400);
        CombatSession combat = Begin(new FightGoal(FightGoalKind.Hold, Rounds: 3), new[] { hero, foe }, new[] { Foe(200, HexCoord.Zero, 400) });
        PassRound(combat);
        PassRound(combat);
        Assert.Equal(3, combat.Combatants.Count);
        Assert.False(combat.IsOver);
        PassRound(combat);
        Assert.Equal((CombatOutcome.Victory, FightGoalState.Reached), (combat.Outcome, combat.GoalState));
        Assert.True(foe.IsAlive && foe.HasFled);
    }

    [Fact]
    public void TheThief_RunsForTheBorder_AndGetsAwayWithThePurse()
    {
        Combatant hero = TestCards.Hero(new HexCoord(-5, 0)), thief = Foe(2, new HexCoord(2, 0)), friend = Foe(3, new HexCoord(3, 0), hp: 90);
        CombatSession combat = Begin(new FightGoal(FightGoalKind.Thief, Who: 2, Rounds: 2), new[] { hero, thief, friend });
        for (int i = 0; i < 12 && combat.GoalState == FightGoalState.Open; i++)
        {
            Combatant current = combat.Current!;
            if (current.Ai is null)
            {
                combat.EndTurn(current);
            }
            else
            {
                MonsterBrain.PlayTurn(combat, current);
            }
        }

        Assert.Equal(FightGoalState.Missed, combat.GoalState);
        Assert.True(thief.HasFled);
        Assert.False(combat.IsOver);
    }

    [Fact]
    public void CatchingTheThief_ReachesTheGoal_WhileTheFightGoesOn()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero), thief = Foe(2, new HexCoord(1, 0)), friend = Foe(3, new HexCoord(3, 0), hp: 90);
        CombatSession combat = Begin(new FightGoal(FightGoalKind.Thief, Who: 2, Rounds: 2), new[] { hero, thief, friend });
        combat.DealDamage(hero, thief, 50);
        Assert.Equal((FightGoalState.Reached, false), (combat.GoalState, combat.IsOver));
    }

    [Fact]
    public void LosingTheOneToProtect_MissesTheGoal_NotTheFight()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero), foe = Foe(2, new HexCoord(3, 0));
        var lost = new Combatant(90, "Voyageur", "traveller", Team.Players, 1, 8, 1, new HexCoord(0, 1), Array.Empty<CardDefinition>(), new SeededRandom(1), new AiProfile { IsHelpless = true });
        CombatSession combat = Begin(new FightGoal(FightGoalKind.Protect, Who: 90), new[] { hero, lost, foe });
        combat.EndTurn(hero);
        Assert.Equal(CombatDecisionKind.EndTurn, MonsterBrain.Decide(combat, lost).Kind);
        combat.DealDamage(foe, lost, 50);
        Assert.Equal((FightGoalState.Missed, false), (combat.GoalState, combat.IsOver));
        combat.DealDamage(hero, foe, 50);
        Assert.Equal((CombatOutcome.Victory, FightGoalState.Missed), (combat.Outcome, combat.GoalState));
    }

    [Fact]
    public void TheRitual_CallsSomething_UnlessTheCasterIsHurt()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero), caster = Foe(2, new HexCoord(4, 0), hp: 60), beast = Foe(200, HexCoord.Zero, 30);
        CombatSession combat = Begin(new FightGoal(FightGoalKind.Ritual, Who: 2, Rounds: 3), new[] { hero, caster }, new[] { beast });
        PassRound(combat);
        Assert.Equal(1, combat.RitualStep);
        Assert.Equal(MonsterIntentKind.Chant, MonsterBrain.Intent(combat, caster).Kind);
        combat.DealDamage(hero, caster, 3);
        // Blessé, il perd le fil et rend le coup ; puis il reprend.
        Assert.False(combat.IsChanting(caster));
        Assert.NotEqual(MonsterIntentKind.Chant, MonsterBrain.Intent(combat, caster).Kind);
        combat.EndTurn(hero);
        Assert.Equal(1, combat.RitualStep);
        Assert.NotEqual(CombatDecisionKind.EndTurn, MonsterBrain.Decide(combat, caster).Kind);
        combat.EndTurn(caster);
        Assert.True(combat.IsChanting(caster));
        PassRound(combat);
        PassRound(combat);
        Assert.Equal(FightGoalState.Missed, combat.GoalState);
        Assert.Contains(beast, combat.Combatants);
        Assert.False(combat.IsChanting(caster));
    }

    [Fact]
    public void KillingTheCaster_StopsTheRitual_AndNothingComes()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero), caster = Foe(2, new HexCoord(4, 0));
        CombatSession combat = Begin(new FightGoal(FightGoalKind.Ritual, Who: 2, Rounds: 3), new[] { hero, caster }, new[] { Foe(200, HexCoord.Zero) });
        combat.DealDamage(hero, caster, 50);
        Assert.Equal((CombatOutcome.Victory, FightGoalState.Reached), (combat.Outcome, combat.GoalState));
    }

    [Fact]
    public void TheOtherScreen_SeesTheSameWaves()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        HexMap map = TestCards.OpenField();
        CombatSession host = new(map, new[] { hero, Foe(2, new HexCoord(1, 0), hp: 2) }, new CombatRules(), new SeededRandom(5))
        {
            Goal = new FightGoal(FightGoalKind.Waves), Waves = new[] { new[] { Foe(200, HexCoord.Zero, 4), Foe(201, HexCoord.Zero, 4) }, new[] { Foe(202, HexCoord.Zero, 4) } },
        };
        CardDefinition? Card(CardSheet sheet) => new[] { TestCards.Bite, TestCards.Strike, TestCards.Parry, TestCards.PreparedBlow }.FirstOrDefault(c => c.Id == sheet.Id);
        CombatSession guest = FightSheet.Of(host, map, 5, ArenaPlace.Plain, 5).Build(new CombatRules(), Card, _ => null)!;
        host.Acted += step =>
        {
            Assert.True(guest.Apply(step));
            Assert.Equal(host.Digest(), guest.Digest());
        };
        host.Start();
        for (int i = 0; i < 200 && !host.IsOver; i++)
        {
            MonsterBrain.PlayTurn(host, host.Current!);
        }

        Assert.True(host.IsOver);
        Assert.Equal(host.Combatants.Count, guest.Combatants.Count);
        Assert.True(host.Combatants.Count > 2);
        Assert.Equal(host.Outcome, guest.Outcome);
    }
}
