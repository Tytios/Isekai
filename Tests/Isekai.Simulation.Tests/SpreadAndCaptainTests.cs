using System.Linq;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>Fourchettes de dégâts, coups dans le vide, meneur d'un autre groupe et arme dans chaque main.</summary>
public class SpreadAndCaptainTests
{
    private static Combatant Mate(int id, HexCoord at, int hp = 20) => new(id, $"Allié {id}", "mate", Team.Players, 1, hp, 10, at, new[] { TestCards.Strike }, new SeededRandom(id), new AiProfile())
    {
        FollowsCaptain = true,
    };

    [Theory]
    [InlineData(5, 10, 4, 6)]
    [InlineData(5, 45, 3, 7)]
    [InlineData(20, 10, 18, 22)]
    [InlineData(20, 45, 11, 29)]
    [InlineData(1, 45, 1, 1)]
    [InlineData(5, 0, 5, 5)]
    public void Range_IsCentredOnTheAverage(int damage, int percent, int low, int high)
        => Assert.Equal((low, high), DamageSpread.Around(damage, percent));

    [Fact]
    public void Dagger_IsSurer_ThanTheAxe()
    {
        Assert.True(DamageSpread.Of("dagger") < DamageSpread.Of("sword"));
        Assert.True(DamageSpread.Of("sword") < DamageSpread.Of("axe"));
        Assert.Equal(DamageSpread.Of("axe"), DamageSpread.Of("dagger+axe"));
    }

    [Fact]
    public void Blow_FallsInsideTheAnnouncedRange()
    {
        CardDefinition wild = new CardDefinition { Id = "wild", Name = "Volée", Cost = 4, Spread = 45, Effects = TestCards.Strike.Effects };
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant monster = TestCards.Monster(new HexCoord(1, 0), hp: 4000);
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, monster);
        (int low, int high) = combat.DamageRange(hero, monster, wild);
        var seen = new System.Collections.Generic.HashSet<int>();
        for (int i = 0; i < 200; i++)
        {
            int before = monster.Hp;
            combat.DealDamage(hero, monster, wild.Effects.OfType<DamageEffect>().First().Amount, card: wild);
            seen.Add(before - monster.Hp);
        }

        Assert.True(low < high);
        Assert.All(seen, d => Assert.InRange(d, low, high));
        Assert.True(seen.Count > 1);
    }

    [Fact]
    public void CardOnAFallenEnemy_IsSpentForNothing()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero, TestCards.Strike, TestCards.Strike);
        Combatant dead = TestCards.Monster(new HexCoord(1, 0), hp: 1);
        Combatant other = TestCards.Monster(new HexCoord(3, 0));
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, dead, other);
        var wasted = TestCards.Record<CardWastedEvent>(combat);
        CardInstance first = hero.Cards.Hand[0], second = hero.Cards.Hand[1];

        Assert.True(combat.TryPlayCard(hero, first, dead));
        int points = hero.DecisionPoints, life = other.Hp;
        Assert.True(combat.TryPlayCard(hero, second, dead));

        Assert.Single(wasted);
        Assert.True(hero.DecisionPoints < points);
        Assert.Equal(life, other.Hp);
        Assert.DoesNotContain(second, hero.Cards.Hand);
    }

    [Fact]
    public void Captain_DecidesForHisOwn_NotForTheHero()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant mate = Mate(50, new HexCoord(0, 1));
        Combatant weak = TestCards.Monster(new HexCoord(2, 0), hp: 4);
        Combatant strong = TestCards.Monster(new HexCoord(2, 1), hp: 30);
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, mate, weak, strong);

        Assert.Same(mate, combat.Captain);
        Assert.Equal(AllyOrderKind.Focus, combat.CaptainOrder?.Kind);
        Assert.Same(weak, combat.CaptainOrder?.Target);
        Assert.Null(combat.Order);
    }

    [Fact]
    public void Captain_CoversTheOneAboutToFall()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        hero.Hp = 2;
        Combatant mate = Mate(50, new HexCoord(0, 1));
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, mate, TestCards.Monster(new HexCoord(1, 0)));

        Assert.Equal(AllyOrderKind.Protect, combat.CaptainOrder?.Kind);
        Assert.Same(hero, combat.CaptainOrder?.Leader);
    }

    [Fact]
    public void WithoutCaptain_NobodyDecides()
    {
        CombatSession combat = TestCards.Start(TestCards.OpenField(), TestCards.Hero(HexCoord.Zero), TestCards.Monster(new HexCoord(1, 0)));
        Assert.Null(combat.Captain);
        Assert.Null(combat.CaptainOrder);
    }

    [Fact]
    public void SecondBlade_MakesOnlyTheSecondAttackCheaper()
    {
        var blow = new CardDefinition { Id = "blow", Name = "Coup", Cost = 2, Effects = TestCards.Strike.Effects };
        Combatant hero = TestCards.Hero(HexCoord.Zero, blow, blow, blow);
        hero.HasTwoBlades = true;
        Combatant monster = TestCards.Monster(new HexCoord(1, 0), hp: 400);
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, monster);
        hero.DecisionPoints = 9;
        var spent = Enumerable.Range(0, 3).Select(_ =>
        {
            int before = hero.DecisionPoints;
            Assert.True(combat.TryPlayCard(hero, TestCards.InHand(hero, blow), monster));
            return before - hero.DecisionPoints;
        }).ToArray();

        Assert.Equal(new[] { 2, 1, 2 }, spent);
    }
}
