using Isekai.Simulation.AI;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Xunit;
using Isekai.Simulation.World;

namespace Isekai.Simulation.Tests;

/// <summary>Comportements selon le type de monstre : slime affamé, loup seul, loups en meute.</summary>
public class MonsterBehaviorTests
{
    private static readonly AiProfile SlimeProfile = new() { SeeksContact = true, StatusPreference = 10 };
    private static readonly AiProfile WolfProfile = new() { Instinct = true, PackTactics = true };

    private static Combatant Wolf(int id, HexCoord position)
        => new(id, "Loup", "wolf", Team.Monsters, 1, 30, 10, position, new[] { TestCards.Bite }, new SeededRandom(id), WolfProfile);

    [Fact]
    public void Slime_GoesForContact_InsteadOfSpittingFromAfar()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant slime = TestCards.Monster(new HexCoord(3, 0), ai: SlimeProfile, deck: new[] { TestCards.Bite, TestCards.Spit });
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, slime);
        combat.EndTurn(hero);

        CombatDecision first = MonsterBrain.Decide(combat, slime);

        Assert.Equal(CombatDecisionKind.Move, first.Kind);
        Assert.Equal(1, first.Destination.DistanceTo(hero.Position));
    }

    [Fact]
    public void Slime_HasNoInstinct_AndStaysInFrontOfAPreparedStrike()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant slime = TestCards.Monster(new HexCoord(1, 0), hp: 30, ai: SlimeProfile);
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, slime);
        combat.TryPlayCard(hero, TestCards.InHand(hero, TestCards.PreparedBlow), slime);

        CombatDecision decision = MonsterBrain.Decide(combat, slime);

        Assert.Equal(CombatDecisionKind.PlayCard, decision.Kind);
    }

    [Fact]
    public void WolfInAPack_LosesItsInstinct_AndKeepsBiting()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant first = Wolf(2, new HexCoord(1, 0));
        Combatant second = Wolf(3, new HexCoord(0, 3));
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, first, second);
        combat.TryPlayCard(hero, TestCards.InHand(hero, TestCards.PreparedBlow), first);

        CombatDecision decision = MonsterBrain.Decide(combat, first);

        Assert.Equal(CombatDecisionKind.PlayCard, decision.Kind);
    }

    [Fact]
    public void LoneWolf_DodgesThePreparedStrike()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant wolf = Wolf(2, new HexCoord(1, 0));
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, wolf);
        combat.TryPlayCard(hero, TestCards.InHand(hero, TestCards.PreparedBlow), wolf);

        CombatDecision decision = MonsterBrain.Decide(combat, wolf);

        Assert.Equal(CombatDecisionKind.Move, decision.Kind);
        Assert.True(decision.Destination.DistanceTo(hero.Position) > 1);
    }

    [Fact]
    public void WolvesInAPack_SurroundTheirPrey()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant first = Wolf(2, new HexCoord(1, 0));
        Combatant second = Wolf(3, new HexCoord(0, 3));
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, first, second);
        combat.EndTurn(hero);
        combat.EndTurn(first);

        CombatDecision decision = MonsterBrain.Decide(combat, second);

        // À l'opposé du premier loup : le héros est pris en tenaille.
        Assert.Equal(CombatDecisionKind.Move, decision.Kind);
        Assert.Equal(new HexCoord(-1, 0), decision.Destination);
    }

    [Fact]
    public void AlertedMonster_SeesFurther_AndPursuesWithinRange()
    {
        Assert.Equal(5, ExplorationAi.PerceptionRange(3, alerted: true));
        Assert.Equal(3, ExplorationAi.PerceptionRange(3, alerted: false));

        var monster = new HexCoord(0, 0);
        Assert.True(ExplorationAi.Pursues(monster, new HexCoord(ExplorationAi.PursuitRange, 0), alerted: true));
        Assert.False(ExplorationAi.Pursues(monster, new HexCoord(ExplorationAi.PursuitRange + 1, 0), alerted: true));
        Assert.False(ExplorationAi.Pursues(monster, new HexCoord(2, 0), alerted: false));
    }

    [Fact]
    public void PackLeader_IsTheStrongestOfAtLeastTwoPackHunters()
    {
        Assert.Null(PackLeader.Pick(new[] { ("wolf", 2, 20, true), ("slime", 3, 10, false) }));
        Assert.Equal(2, PackLeader.Pick(new[] { ("wolf", 2, 20, true), ("slime", 5, 10, false), ("wolf", 3, 18, true) }));
        Assert.Equal(0, PackLeader.Pick(new[] { ("wolf", 2, 20, true), ("wolf", 2, 20, true) }));
    }
}
