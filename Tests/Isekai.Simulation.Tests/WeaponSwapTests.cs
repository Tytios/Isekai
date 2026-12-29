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

/// <summary>L'arme dans le dos : la sortir en plein combat, ses cartes, son élan, son prix.</summary>
public class WeaponSwapTests
{
    private static readonly CardDefinition Shot = new()
    {
        Id = "shot", Name = "Tir", Cost = 3, MinRange = 2, MaxRange = 5, Effects = new ICardEffect[] { new DamageEffect(3) },
    };

    private static readonly CardDefinition FromBag = new()
    {
        Id = "find", Name = "Pierre", Cost = 2, MinRange = 2, MaxRange = 4, ItemId = "find", ExhaustOnPlay = true, Effects = new ICardEffect[] { new DamageEffect(3) },
    };

    private static Combatant Armed(params CardDefinition[] deck)
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero, deck);
        hero.HeldName = "Épée";
        hero.Reserve = new WeaponSet("Arc", new CardPiles(new[] { Shot, Shot, Shot }, new SeededRandom(3))) { Power = 1 };
        return hero;
    }

    private static CombatSession Fight(Combatant hero, Combatant monster) => TestCards.Start(TestCards.OpenField(), hero, monster);

    [Fact]
    public void Swapping_BringsTheOtherHand_AndKeepsTheFirstOneForLater()
    {
        Combatant hero = Armed();
        CombatSession combat = Fight(hero, TestCards.Monster(new HexCoord(3, 0), hp: 40));
        List<string> before = hero.Cards.Hand.Select(c => c.Definition.Id).ToList();

        Assert.True(combat.TrySwapWeapon(hero));
        Assert.All(hero.Cards.Hand, c => Assert.Equal("shot", c.Definition.Id));
        Assert.Equal(("Arc", "Épée"), (hero.HeldName, hero.Reserve!.Name));
        Assert.Equal(1, hero.WeaponPower);
        Assert.Equal(before, hero.Reserve.Cards.Hand.Select(c => c.Definition.Id));
        Assert.Equal(10 - combat.Rules.SwapCost, hero.DecisionPoints);
        Assert.True(hero.UsesReserve);
    }

    [Fact]
    public void Swapping_IsOncePerTurn_AndNeedsSomethingOnTheBack()
    {
        Combatant hero = Armed();
        CombatSession combat = Fight(hero, TestCards.Monster(new HexCoord(3, 0), hp: 40));
        Assert.True(combat.TrySwapWeapon(hero));
        Assert.False(combat.CanSwapWeapon(hero));
        Assert.False(combat.TrySwapWeapon(hero));

        Combatant bare = TestCards.Hero(HexCoord.Zero);
        Assert.False(Fight(bare, TestCards.Monster(new HexCoord(3, 0))).TrySwapWeapon(bare));
    }

    [Fact]
    public void Momentum_StrengthensOneAttackOnly()
    {
        Combatant hero = Armed();
        Combatant monster = TestCards.Monster(new HexCoord(3, 0), hp: 40);
        CombatSession combat = Fight(hero, monster);
        combat.TrySwapWeapon(hero);

        // 3 du tir, 1 de l'arc, 2 de l'élan ; puis le tir et l'arc seuls.
        Assert.True(combat.TryPlayCard(hero, hero.Cards.Hand[0], monster));
        Assert.Equal(34, monster.Hp);
        Assert.True(combat.TryPlayCard(hero, hero.Cards.Hand[0], monster));
        Assert.Equal(30, monster.Hp);
    }

    [Fact]
    public void StatusCards_FollowTheFighter_NotTheWeapon()
    {
        Combatant hero = Armed();
        CombatSession combat = Fight(hero, TestCards.Monster(new HexCoord(3, 0)));
        hero.Cards.Add(new CardInstance(TestCards.SpitStatus), PileDestination.Hand, 5, new SeededRandom(1));
        combat.TrySwapWeapon(hero);
        Assert.Contains(hero.Cards.Hand, c => c.Definition.Id == "spit_status");
        Assert.DoesNotContain(hero.Reserve!.Cards.Hand, c => c.Definition.Id == "spit_status");
    }

    [Fact]
    public void AFoundCard_StaysAtHand_WhateverTheWeapon_AndServesOnce()
    {
        Combatant hero = Armed();
        hero.Cards.AddToBelt(new CardInstance(FromBag));
        Combatant monster = TestCards.Monster(new HexCoord(3, 0), hp: 40);
        CombatSession combat = Fight(hero, monster);
        combat.TrySwapWeapon(hero);
        Assert.True(combat.TryPlayCard(hero, Assert.Single(hero.Cards.Belt), monster));
        Assert.Empty(hero.Cards.Belt);
        // 3 de la pierre et 2 de l'élan : l'arc tenu n'y ajoute rien.
        Assert.Equal(35, monster.Hp);
    }

    [Fact]
    public void ThePlan_ShowsTheOtherHand_WithoutTouchingTheFight()
    {
        Combatant hero = Armed();
        Combatant monster = TestCards.Monster(new HexCoord(3, 0), hp: 40);
        CombatSession combat = Fight(hero, monster);
        var plan = new TurnPlanner(combat, hero);

        Assert.True(plan.TryAddSwap());
        Assert.False(plan.TryAddSwap());
        CardInstance shot = plan.Ghost.Cards.Hand[0];
        Assert.True(plan.TryAddCard(shot, monster));
        Assert.Equal(34, plan.Project(monster).Hp);
        Assert.False(hero.UsesReserve);
        Assert.Equal(40, monster.Hp);

        // Renoncer au changement d'arme emporte la carte de l'arc : on ne l'a plus en main.
        plan.RemoveAt(0);
        Assert.False(plan.Ghost.UsesReserve);
        Assert.DoesNotContain(plan.Actions, a => a is PlannedCard);
    }

    [Fact]
    public void ACompanion_DrawsTheOtherWeapon_WhenHisOwnReachesNobody()
    {
        Combatant friend = new(1, "Ami", "ami", Team.Players, 1, 30, 5, HexCoord.Zero, new[] { TestCards.Strike }, new SeededRandom(1), new AiProfile())
        {
            Reserve = new WeaponSet("Arc", new CardPiles(new[] { Shot }, new SeededRandom(3))),
        };
        Combatant monster = TestCards.Monster(new HexCoord(5, 0), hp: 40);
        CombatSession combat = Fight(friend, monster);
        MonsterBrain.PlayTurn(combat, friend);
        Assert.True(friend.UsesReserve);
        Assert.True(monster.Hp < 40);
    }

    [Fact]
    public void TheWeaponOnTheBack_TravelsToTheOtherComputer()
    {
        Combatant hero = Armed();
        Combatant monster = TestCards.Monster(new HexCoord(3, 0), hp: 40);
        HexMap map = TestCards.OpenField();
        var combat = new CombatSession(map, new[] { hero, monster }, new CombatRules(), new SeededRandom(9));
        var message = new FightOpenMessage(FightSheet.Of(combat, map, 5, ArenaPlace.Plain, 9), 3, null, new List<int>());
        var received = Assert.IsType<FightOpenMessage>(NetCodec.Decode(NetCodec.Encode(message)));
        CardDefinition? Find(CardSheet c) => new[] { Shot, TestCards.Strike, TestCards.Parry, TestCards.PreparedBlow, TestCards.Bite }.FirstOrDefault(d => d.Id == c.Id);
        CombatSession other = received.Sheet.Build(new CombatRules(), Find, _ => null)!;

        combat.Acted += step =>
        {
            Assert.True(other.Apply(step), step.ToString());
            Assert.Equal(combat.Digest(), other.Digest());
        };
        combat.Start();
        Assert.True(combat.TrySwapWeapon(hero));
        Assert.True(combat.TryPlayCard(hero, hero.Cards.Hand[0], monster));
        Assert.Equal("Arc", other.Combatants.First(c => c.Id == hero.Id).HeldName);
    }
}
