using System;
using System.Linq;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Progression;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>L'arbre de compétences : ce qu'on peut apprendre, et ce que ça change en combat.</summary>
public class SkillTreeTests
{
    private static readonly SkillTree Tree = new(new[]
    {
        new SkillNode("foot", 0, 1, Array.Empty<string>(), SkillEffect.Opening, 2),
        new SkillNode("left", 0, 1, new[] { "foot" }, SkillEffect.Block, 1),
        new SkillNode("right", 0, 1, new[] { "foot" }, SkillEffect.MaxHp, 4),
        new SkillNode("crown", 0, 3, new[] { "left", "right" }, SkillEffect.Survive, 1),
    });

    private static Combatant Hero(Perks perks, int? hp = null)
        => new(1, "Héros", "hero", Team.Players, 1, 30, 10, HexCoord.Zero, new[] { TestCards.Strike, TestCards.Parry }, new SeededRandom(1), currentHp: hp) { Perks = perks };

    [Fact]
    public void Points_ComeWithLevels_AndThePathOpensStepByStep()
    {
        Assert.Equal(0, SkillTree.PointsAt(1));
        Assert.Equal(SkillState.TooDear, Tree.StateOf("foot", 1, Array.Empty<string>()));
        Assert.Equal(SkillState.Open, Tree.StateOf("foot", 2, Array.Empty<string>()));
        Assert.Equal(SkillState.Locked, Tree.StateOf("left", 9, Array.Empty<string>()));
        Assert.Equal(SkillState.TooDear, Tree.StateOf("left", 2, new[] { "foot" }));
        // Une seule des deux branches suffit pour atteindre le sommet.
        Assert.Equal(SkillState.Open, Tree.StateOf("crown", 6, new[] { "foot", "right" }));
        Assert.Equal(0, Tree.Left(6, new[] { "foot", "right", "crown" }));
    }

    [Fact]
    public void Repair_KeepsWhatHoldsTogether_WhateverTheOrder()
    {
        Assert.Equal(new[] { "foot", "right", "crown" }, Tree.Repair(new[] { "crown", "gone", "right", "foot" }, 6));
        Assert.Empty(Tree.Repair(new[] { "crown", "left" }, 20));
        Assert.Equal(new[] { "foot" }, Tree.Repair(new[] { "foot", "left" }, 2));
    }

    [Fact]
    public void Perks_AddUpWhatWasLearned()
    {
        Perks perks = Tree.PerksOf(new[] { "foot", "left", "crown" });
        Assert.Equal((2, 1, 1), (perks.Opening, perks.Block, perks.Survive));
        Assert.Equal(4, Tree.Total(SkillEffect.MaxHp, new[] { "right" }));
    }

    [Fact]
    public void Opening_OnlyCountsInTheFirstRound()
    {
        Combatant hero = Hero(new Perks { Opening = 2 }), foe = TestCards.Monster(new HexCoord(1, 0), hp: 60);
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, foe);
        int first = combat.PreviewDamage(hero, foe, 4, TestCards.Strike);
        combat.EndTurn(hero);
        combat.EndTurn(foe);
        Assert.Equal(2, combat.Round);
        Assert.Equal(first - 2, combat.PreviewDamage(hero, foe, 4, TestCards.Strike));
    }

    [Fact]
    public void Guard_IsUpWhenTheFightStarts_AndBlockCardsGiveMore()
    {
        Combatant hero = Hero(new Perks { Guard = 4, Block = 1 });
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, TestCards.Monster(new HexCoord(3, 0)));
        Assert.Equal(4, hero.Block);
        combat.TryPlayCard(hero, TestCards.InHand(hero, TestCards.Parry), null);
        Assert.Equal(10, hero.Block);
    }

    [Fact]
    public void LastChance_KeepsHimStanding_Once()
    {
        Combatant hero = Hero(new Perks { Survive = 1 }, hp: 3), foe = TestCards.Monster(new HexCoord(1, 0), hp: 60);
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, foe);
        combat.DealDamage(foe, hero, 20);
        Assert.Equal(1, hero.Hp);
        combat.DealDamage(foe, hero, 20);
        Assert.False(hero.IsAlive);
    }

    [Fact]
    public void StatusWard_TurnsTheFirstOneAway()
    {
        Combatant hero = Hero(new Perks { StatusWard = 1 });
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, TestCards.Monster(new HexCoord(3, 0)));
        combat.AddStatusCard(hero, TestCards.FearStatus, PileDestination.Hand);
        Assert.DoesNotContain(hero.Cards.Hand, c => c.Definition == TestCards.FearStatus);
        combat.AddStatusCard(hero, TestCards.FearStatus, PileDestination.Hand);
        Assert.Contains(hero.Cards.Hand, c => c.Definition == TestCards.FearStatus);
    }

    [Fact]
    public void AKill_GivesPointsBack_OncePerTurn()
    {
        var hero = new Combatant(1, "Héros", "hero", Team.Players, 1, 30, 12, HexCoord.Zero, new[] { TestCards.Strike, TestCards.Strike }, new SeededRandom(1)) { Perks = new Perks { KillPoints = 2 } };
        Combatant Weak(int id, HexCoord at) => new(id, "Proie", "prey", Team.Monsters, 1, 1, 8, at, new[] { TestCards.Bite }, new SeededRandom(id), new AiProfile());
        Combatant one = Weak(2, new HexCoord(1, 0)), two = Weak(3, new HexCoord(0, 1)), three = Weak(4, new HexCoord(-3, 0));
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, one, two, three);
        combat.TryPlayCard(hero, hero.Cards.Hand[0], one);
        Assert.Equal(12 - 4 + 2, hero.DecisionPoints);
        combat.TryPlayCard(hero, hero.Cards.Hand[0], two);
        Assert.Equal(12 - 8 + 2, hero.DecisionPoints);
    }

    [Fact]
    public void FreeSteps_AreGivenEachTurn()
    {
        Combatant hero = Hero(new Perks { FreeSteps = 1 });
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, TestCards.Monster(new HexCoord(4, 0)));
        combat.TryMove(hero, new HexCoord(-1, 0));
        Assert.Equal(10, hero.DecisionPoints);
    }
}
