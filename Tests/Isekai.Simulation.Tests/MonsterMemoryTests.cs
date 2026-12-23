using Isekai.Simulation.AI;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>Mémoire des monstres : une espèce apprend à esquiver les coups préparés.</summary>
public class MonsterMemoryTests
{
    private static readonly AiProfile SlimeProfile = new() { SeeksContact = true };

    [Fact]
    public void Species_BecomesWary_AfterTakingTwoPreparedStrikes()
    {
        var memory = new MonsterMemory();
        for (int fight = 0; fight < 2; fight++)
        {
            Combatant hero = TestCards.Hero(HexCoord.Zero);
            Combatant slime = TestCards.Monster(new HexCoord(1, 0), hp: 50, ai: SlimeProfile);
            CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, slime);
            using var watch = memory.Watch(combat);

            combat.TryPlayCard(hero, TestCards.InHand(hero, TestCards.PreparedBlow), slime);
            combat.EndTurn(hero);
            combat.EndTurn(slime);
        }

        Assert.True(memory.IsWary("monster"));
        Assert.True(memory.Apply("monster", SlimeProfile).WaryOfPreparedStrikes);
        Assert.False(memory.Apply("wolf", SlimeProfile).WaryOfPreparedStrikes);
    }

    [Fact]
    public void WaryMonster_DodgesThePreparedStrike_EvenWithoutInstinct()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant slime = TestCards.Monster(new HexCoord(1, 0), hp: 50, ai: SlimeProfile with { WaryOfPreparedStrikes = true });
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, slime);
        combat.TryPlayCard(hero, TestCards.InHand(hero, TestCards.PreparedBlow), slime);
        combat.EndTurn(hero);

        CombatDecision decision = MonsterBrain.Decide(combat, slime);

        Assert.Equal(CombatDecisionKind.Move, decision.Kind);
        Assert.True(decision.Destination.DistanceTo(hero.Position) > 1);
    }

    [Fact]
    public void NaiveSlime_StaysInContact()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant slime = TestCards.Monster(new HexCoord(1, 0), hp: 50, ai: SlimeProfile);
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, slime);
        combat.TryPlayCard(hero, TestCards.InHand(hero, TestCards.PreparedBlow), slime);
        combat.EndTurn(hero);

        CombatDecision decision = MonsterBrain.Decide(combat, slime);

        Assert.False(decision.Kind == CombatDecisionKind.Move && decision.Destination.DistanceTo(hero.Position) > 1);
    }
}
