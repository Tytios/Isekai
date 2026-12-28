using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Progression;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>Les pièces rares : chacune change une façon de se battre.</summary>
public class GearKnackTests
{
    private static Combatant Hero(Perks perks, int hp = 30, params CardDefinition[] deck)
        => new(1, "Héros", "hero", Team.Players, 1, 30, 10, HexCoord.Zero, deck.Length > 0 ? deck : new[] { TestCards.Strike, TestCards.Strike, TestCards.Parry }, new SeededRandom(1), currentHp: hp) { Perks = perks };

    private static void PassRound(CombatSession combat, params Combatant[] all)
    {
        foreach (Combatant one in all)
        {
            combat.EndTurn(one);
        }
    }

    [Fact]
    public void WornPieces_AddToWhatWasLearned_UnlessTheyAreBroken()
    {
        var known = new Dictionary<string, GearDefinition>
        {
            ["boots"] = new("boots", GearKind.Boots, new GearStats(), GearKnack.Stride, 3),
            ["hat"] = new("hat", GearKind.Hat, new GearStats(MaxHp: 2), GearKnack.Patience, 5),
        };
        var outfit = new Outfit(known, new Dictionary<WornSlot, string> { [WornSlot.Boots] = "boots", [WornSlot.Hat] = "hat" });
        Perks perks = outfit.PerksWith(new Perks { Opening = 1 });
        Assert.Equal((1, 3, 5), (perks.Opening, perks.Stride, perks.Patience));

        outfit.Works = piece => piece.ItemId != "hat";
        Assert.Equal(0, outfit.PerksWith(Perks.None).Patience);
    }

    [Fact]
    public void Stride_CountsAfterThreeSteps_AndOnlyThisTurn()
    {
        Combatant hero = Hero(new Perks { Stride = 3 }), foe = TestCards.Monster(new HexCoord(5, 0), hp: 60);
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, foe);
        combat.TryMove(hero, new HexCoord(2, 0));
        Assert.Equal(0, combat.PerkDamage(hero));
        combat.TryMove(hero, new HexCoord(3, 0));
        Assert.Equal(3, combat.PerkDamage(hero));
        PassRound(combat, hero, foe);
        Assert.Equal(0, combat.PerkDamage(hero));
    }

    [Fact]
    public void Spare_TurnsUnspentPointsIntoBlock()
    {
        Combatant hero = Hero(new Perks { Spare = 2 });
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, TestCards.Monster(new HexCoord(4, 0), hp: 60));
        combat.EndTurn(hero);
        Assert.Equal(Perks.SpareLimit * 2, hero.Block);
    }

    [Fact]
    public void Patience_RewardsAQuietTurn_Once()
    {
        Combatant hero = Hero(new Perks { Patience = 5 }), foe = TestCards.Monster(new HexCoord(1, 0), hp: 60);
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, foe);
        Assert.Equal(0, combat.PerkDamage(hero));
        PassRound(combat, hero, foe);
        Assert.Equal(5, combat.PerkDamage(hero));
        Assert.True(combat.TryPlayCard(hero, TestCards.InHand(hero, TestCards.Strike), foe));
        Assert.Equal(0, combat.PerkDamage(hero));
        PassRound(combat, hero, foe);
        Assert.Equal(0, combat.PerkDamage(hero));
    }

    [Fact]
    public void Pact_GivesAPoint_AndNeverTakesTheLastDrop()
    {
        Combatant hero = Hero(new Perks { Pact = 2 }), foe = TestCards.Monster(new HexCoord(5, 0), hp: 60);
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, foe);
        Assert.Equal((28, 11), (hero.Hp, hero.DecisionPoints));
        combat.DealDamage(foe, hero, 26);
        PassRound(combat, hero, foe);
        Assert.Equal(1, hero.Hp);
        Assert.True(hero.IsAlive);
    }

    [Fact]
    public void Thorns_HurtWhoeverStrikesFromCloseBy()
    {
        Combatant hero = Hero(new Perks { Thorns = 2 }), near = TestCards.Monster(new HexCoord(1, 0), hp: 20);
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, near);
        combat.DealDamage(near, hero, 3);
        Assert.Equal(18, near.Hp);
        combat.DealDamage(hero, near, 1);
        Assert.Equal(27, hero.Hp);
    }

    [Fact]
    public void Grudge_CountsStatusCardsInHand()
    {
        Combatant hero = Hero(new Perks { Grudge = 2 });
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, TestCards.Monster(new HexCoord(3, 0)));
        combat.AddStatusCard(hero, TestCards.SpitStatus, PileDestination.Hand);
        combat.AddStatusCard(hero, TestCards.SpitStatus, PileDestination.Hand);
        Assert.Equal(4, combat.PerkDamage(hero));
    }

    [Fact]
    public void Chase_GivesSteps_WhenAFoeFalls()
    {
        Combatant hero = Hero(new Perks { Chase = 3 }), weak = TestCards.Monster(new HexCoord(1, 0), hp: 1);
        var other = new Combatant(9, "Autre", "other", Team.Monsters, 1, 20, 4, new HexCoord(5, 0), new[] { TestCards.Bite }, new SeededRandom(2), new AiProfile());
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, weak, other);
        int left = hero.DecisionPoints - TestCards.Strike.Cost;
        combat.TryPlayCard(hero, TestCards.InHand(hero, TestCards.Strike), weak);
        Assert.Equal((6, left), (hero.StepsLeft, hero.DecisionPoints));
    }

    [Fact]
    public void Rooted_HealsWhoStaysPut_AndCannotBePushed()
    {
        Combatant hero = Hero(new Perks { Rooted = 3 }, hp: 20), foe = TestCards.Monster(new HexCoord(5, 0), hp: 60);
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, foe);
        PassRound(combat, hero, foe);
        Assert.Equal(23, hero.Hp);
        combat.TryMove(hero, new HexCoord(0, 1));
        PassRound(combat, hero, foe);
        Assert.Equal(23, hero.Hp);
        Assert.Equal(PushEnd.Held, combat.ForecastPush(foe.Position, hero, 2).End);
    }

    [Fact]
    public void Shell_CapsASingleBlow_NotTheSum()
    {
        Combatant hero = Hero(new Perks { Shell = 30 }), brute = TestCards.Monster(new HexCoord(1, 0), hp: 60);
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, brute);
        Assert.Equal(9, combat.PreviewDamage(brute, hero, 40));
        Assert.Equal(4, combat.PreviewDamage(brute, hero, 4));
        combat.DealDamage(brute, hero, 40);
        combat.DealDamage(brute, hero, 40);
        Assert.Equal(12, hero.Hp);
    }

    [Fact]
    public void Spark_JumpsToTheNeighbours_OncePerTurn()
    {
        Combatant hero = Hero(new Perks { Spark = 4 }), foe = TestCards.Monster(new HexCoord(1, 0), hp: 60);
        var second = new Combatant(9, "Autre", "other", Team.Monsters, 1, 20, 4, new HexCoord(2, 0), new[] { TestCards.Bite }, new SeededRandom(2), new AiProfile());
        var far = new Combatant(10, "Loin", "other", Team.Monsters, 1, 20, 4, new HexCoord(4, 0), new[] { TestCards.Bite }, new SeededRandom(3), new AiProfile());
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, foe, second, far);
        combat.TryPlayCard(hero, TestCards.InHand(hero, TestCards.Strike), foe);
        Assert.Equal((16, 20), (second.Hp, far.Hp));
        combat.TryPlayCard(hero, TestCards.InHand(hero, TestCards.Strike), foe);
        Assert.Equal(16, second.Hp);
    }

    [Fact]
    public void Preview_ShowsTheSameThing()
    {
        Combatant hero = Hero(new Perks { Stride = 3, Spare = 1 });
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, TestCards.Monster(new HexCoord(5, 0), hp: 60));
        combat.TryMove(hero, new HexCoord(3, 0));
        CombatSession copy = combat.CreatePreview();
        Assert.Equal(3, copy.PerkDamage(copy.Combatants.First(c => c.Id == hero.Id)));
    }
}
