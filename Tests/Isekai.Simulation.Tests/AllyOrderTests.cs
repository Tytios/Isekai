using System.Linq;
using Isekai.Simulation.AI;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>Consignes du héros à ses alliés (§10) : l'allié obéit, mais joue lui-même.</summary>
public class AllyOrderTests
{
    private static Combatant Ally(HexCoord position, int hp = 40, params CardDefinition[] deck)
        => new(5, "Brann", "barbarian", Team.Players, 1, hp, 10, position, deck.Length == 0 ? new[] { TestCards.Bite, TestCards.Bite } : deck, new SeededRandom(5), new AiProfile { SeeksContact = true });

    private static Combatant Foe(int id, HexCoord position, int hp = 60)
        => new(id, $"Ennemi {id}", "monster", Team.Monsters, 1, hp, 10, position, new[] { TestCards.Bite }, new SeededRandom(id), new AiProfile());

    [Fact]
    public void Orders_AreGivenOnOnesOwnTurn_ToActualAllies()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant ally = Ally(new HexCoord(-1, 0));
        Combatant foe = Foe(2, new HexCoord(3, 0));
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, ally, foe);

        Assert.False(combat.TryGiveOrder(hero, AllyOrderKind.Focus));
        Assert.False(combat.TryGiveOrder(hero, AllyOrderKind.Focus, ally));
        Assert.False(combat.TryGiveOrder(ally, AllyOrderKind.Protect));
        Assert.True(combat.TryGiveOrder(hero, AllyOrderKind.Focus, foe));
        Assert.Equal(AllyOrderKind.Focus, combat.OrderFor(ally)!.Kind);
        Assert.Null(combat.OrderFor(foe));

        combat.EndTurn(hero);
        Assert.False(combat.TryGiveOrder(hero, null));

        Combatant alone = TestCards.Hero(HexCoord.Zero);
        Assert.False(TestCards.Start(TestCards.OpenField(), alone, Foe(2, new HexCoord(3, 0))).TryGiveOrder(alone, AllyOrderKind.Protect));
    }

    [Fact]
    public void Focus_SendsTheAllyToTheChosenEnemy()
    {
        int Played(bool ordered)
        {
            Combatant hero = TestCards.Hero(new HexCoord(-3, 0));
            Combatant ally = Ally(HexCoord.Zero);
            Combatant near = Foe(2, new HexCoord(1, 0));
            Combatant far = Foe(3, new HexCoord(3, -3));
            CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, ally, near, far);
            if (ordered)
            {
                Assert.True(combat.TryGiveOrder(hero, AllyOrderKind.Focus, far));
            }

            combat.EndTurn(hero);
            MonsterBrain.PlayTurn(combat, ally);
            return far.MaxHp - far.Hp;
        }

        Assert.Equal(0, Played(ordered: false));
        Assert.True(Played(ordered: true) > 0);
    }

    [Fact]
    public void Protect_BringsTheAllyToTheHerosSide()
    {
        Combatant hero = TestCards.Hero(new HexCoord(-3, 0));
        Combatant ally = Ally(new HexCoord(1, 0));
        Combatant foe = Foe(2, new HexCoord(4, 0));
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, ally, foe);
        combat.TryGiveOrder(hero, AllyOrderKind.Protect);
        combat.EndTurn(hero);

        MonsterBrain.PlayTurn(combat, ally);

        Assert.Equal(1, ally.Position.DistanceTo(hero.Position));
    }

    [Fact]
    public void Protect_TheAllyTakesTheFirstBlowOfTheRound()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant ally = Ally(new HexCoord(-1, 0));
        var foe = new Combatant(2, "Ennemi", "monster", Team.Monsters, 1, 60, 10, new HexCoord(1, 0), new[] { TestCards.Bite, TestCards.Bite }, new SeededRandom(2), new AiProfile());
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, ally, foe);
        combat.TryGiveOrder(hero, AllyOrderKind.Protect);
        combat.EndTurn(hero);
        combat.EndTurn(ally);

        Assert.Same(ally, combat.GuardOf(hero, foe));
        Assert.True(combat.TryPlayCard(foe, foe.Cards.Hand[0], hero));
        Assert.Equal((30, 37), (hero.Hp, ally.Hp));

        // Une seule fois par tour.
        Assert.True(combat.TryPlayCard(foe, foe.Cards.Hand[0], hero));
        Assert.Equal((27, 37), (hero.Hp, ally.Hp));
        combat.EndTurn(foe);
        combat.EndTurn(hero);
        combat.EndTurn(ally);
        Assert.Same(ally, combat.GuardOf(hero, foe));
    }

    [Fact]
    public void FallBack_MovesAwayWithoutLeavingTheFight()
    {
        Combatant hero = TestCards.Hero(new HexCoord(-1, 0));
        Combatant ally = Ally(HexCoord.Zero);
        Combatant foe = Foe(2, new HexCoord(1, 0));
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, ally, foe);
        combat.TryGiveOrder(hero, AllyOrderKind.FallBack);
        combat.EndTurn(hero);

        MonsterBrain.PlayTurn(combat, ally);

        Assert.True(ally.Position.DistanceTo(foe.Position) >= 4);
        Assert.False(ally.IsFleeing);
    }

    [Fact]
    public void FocusOrder_Lapses_WhenItsTargetFalls()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant ally = Ally(new HexCoord(-1, 0));
        Combatant marked = Foe(2, new HexCoord(1, 0));
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, ally, marked, Foe(3, new HexCoord(4, 0)));
        combat.TryGiveOrder(hero, AllyOrderKind.Focus, marked);

        combat.DealDamage(hero, marked, 200);

        Assert.Null(combat.OrderFor(ally));
    }
}
