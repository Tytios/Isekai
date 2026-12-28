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

    /// <summary>Comme le vrai slime : son crachat ne porte pas au contact, son coup seulement au contact.</summary>
    private static Combatant RealSlime(int distance, int points) => new(2, "Slime", "slime", Team.Monsters, 1, 14, points, new HexCoord(distance, 0), new[]
    {
        TestCards.Bite,
        new Cards.CardDefinition
        {
            Id = "far_spit", Name = "Crachat", Cost = 4, MinRange = 2, MaxRange = 3,
            Effects = new Cards.ICardEffect[] { new Cards.AddStatusCardEffect(TestCards.SpitStatus, Cards.PileDestination.Hand) },
        },
    }, new SeededRandom(2), SlimeProfile);

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void Slime_AttacksEveryTurn_InsteadOfWalkingBackAndForth(int distance)
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant slime = RealSlime(distance, points: 9);
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, slime);
        var moves = TestCards.Record<CombatantMovedEvent>(combat);
        for (int round = 0; round < 4 && !combat.IsOver; round++)
        {
            combat.EndTurn(hero);
            int cardsBefore = combat.CardUses.Count;
            moves.Clear();

            MonsterBrain.PlayTurn(combat, slime);

            Assert.True(combat.CardUses.Count > cardsBefore, $"tour {round} : aucune attaque");
            Assert.True(moves.Count <= 2, $"tour {round} : {moves.Count} déplacements");
        }
    }

    [Fact]
    public void Slime_WithNothingToPlay_StaysAtContact()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant slime = RealSlime(1, points: 3);
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, slime);
        combat.EndTurn(hero);

        Assert.Equal(CombatDecisionKind.EndTurn, MonsterBrain.Decide(combat, slime).Kind);
    }

    [Fact]
    public void Slime_HasNoInstinct_AndStaysInFrontOfAPreparedStrike()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant slime = TestCards.Monster(new HexCoord(1, 0), hp: 30, ai: SlimeProfile);
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, slime);
        combat.TryPlayCard(hero, TestCards.InHand(hero, TestCards.PreparedBlow), slime);
        combat.EndTurn(hero);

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
        combat.EndTurn(hero);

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
        combat.EndTurn(hero);

        var moves = TestCards.Record<CombatantMovedEvent>(combat);
        var hits = TestCards.Record<DamageDealtEvent>(combat);
        MonsterBrain.PlayTurn(combat, wolf);

        // Il mord puisqu'il en a les moyens, puis recule une seule fois : pas d'aller-retour.
        Assert.True(wolf.Position.DistanceTo(hero.Position) > 1);
        Assert.Contains(hits, h => h.Source == wolf);
        Assert.Single(moves, m => m.Combatant == wolf);
    }

    [Fact]
    public void WolvesInAPack_SurroundTheirPrey()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant first = Wolf(2, new HexCoord(1, 0));
        Combatant second = Wolf(3, new HexCoord(-1, 3));
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, first, second);
        combat.EndTurn(hero);
        combat.EndTurn(first);

        CombatDecision decision = MonsterBrain.Decide(combat, second);

        // À l'opposé du premier loup : le héros est pris en tenaille.
        Assert.Equal(CombatDecisionKind.Move, decision.Kind);
        Assert.Equal(new HexCoord(-1, 0), decision.Destination);
    }

    [Fact]
    public void PackLeader_IsTheStrongestOfAtLeastTwoPackHunters()
    {
        Assert.Null(PackLeader.Pick(new[] { ("wolf", 2, 20, true), ("slime", 3, 10, false) }));
        Assert.Equal(2, PackLeader.Pick(new[] { ("wolf", 2, 20, true), ("slime", 5, 10, false), ("wolf", 3, 18, true) }));
        Assert.Equal(0, PackLeader.Pick(new[] { ("wolf", 2, 20, true), ("wolf", 2, 20, true) }));
    }
}
