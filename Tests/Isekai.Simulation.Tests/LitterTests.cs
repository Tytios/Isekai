using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Network;
using Isekai.Simulation.World;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>Ce qui traîne sur le terrain se gagne en y allant.</summary>
public class LitterTests
{
    private static (CombatSession Combat, Combatant Hero, Combatant Monster) Fight(params HexCoord[] litter)
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant monster = TestCards.Monster(new HexCoord(4, 0), hp: 40);
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, monster);
        litter.ToList().ForEach(cell => combat.Drop(cell, TestCards.Strike));
        return (combat, hero, monster);
    }

    [Fact]
    public void NothingIsAtHand_UntilTheHeroWalksOnTheCell()
    {
        (CombatSession combat, Combatant hero, _) = Fight(new HexCoord(2, 0));
        var picked = new List<LitterPickedUpEvent>();
        combat.Events.Subscribe<LitterPickedUpEvent>(picked.Add);
        Assert.Empty(hero.Cards.Belt);
        int before = combat.Digest();

        // Passer par la case suffit, et se baisser ne coûte aucun PD.
        Assert.True(combat.TryMove(hero, new HexCoord(3, 0)));

        Assert.Equal(TestCards.Strike, Assert.Single(hero.Cards.Belt).Definition);
        Assert.Equal(10, hero.DecisionPoints);
        Assert.Empty(combat.Litter);
        Assert.Equal(new HexCoord(2, 0), Assert.Single(picked).Cell);
        Assert.NotEqual(before, combat.Digest());
    }

    [Fact]
    public void Monsters_LeaveItWhereItLies()
    {
        (CombatSession combat, Combatant hero, Combatant monster) = Fight(new HexCoord(3, 0));
        combat.EndTurn(hero);
        Assert.True(combat.TryMove(monster, new HexCoord(3, 0)));
        Assert.Single(combat.Litter);
        Assert.Empty(monster.Cards.Belt);
    }

    [Fact]
    public void ThePlan_PlaysWhatItWillPickUp_WithoutTouchingTheFight()
    {
        (CombatSession combat, Combatant hero, Combatant monster) = Fight(new HexCoord(2, 0));
        var plan = new TurnPlanner(combat, hero);
        Assert.True(plan.TryAddMove(new HexCoord(3, 0)));
        Assert.True(plan.TryAddCard(Assert.Single(plan.Ghost.Cards.Belt), monster));
        Assert.Empty(hero.Cards.Belt);
        Assert.Single(combat.Litter);

        Assert.Equal(2, plan.Execute());
        Assert.True(monster.Hp < 40);
        Assert.Empty(combat.Litter);
        Assert.Empty(hero.Cards.Belt);
    }

    [Fact]
    public void Spots_AreFreeWithinReach_AndNeverUnderHisNose()
    {
        (CombatSession combat, Combatant hero, Combatant monster) = Fight(new HexCoord(0, 2));
        List<HexCoord> spots = combat.LitterSpots(hero, 100, new SeededRandom(3));
        Assert.NotEmpty(spots);
        Assert.All(spots, c => Assert.InRange(c.DistanceTo(hero.Position), 2, 4));
        Assert.All(spots, c => Assert.True(combat.CanStand(c)));
        Assert.DoesNotContain(monster.Position, spots);
        Assert.DoesNotContain(new HexCoord(0, 2), spots);
        Assert.Equal(2, combat.LitterSpots(hero, 2, new SeededRandom(3)).Count);
    }

    [Fact]
    public void TheOtherScreen_SeesTheSameThings()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero, TestCards.Strike);
        CombatSession combat = new(TestCards.OpenField(), new[] { hero, TestCards.Monster(new HexCoord(4, 0)) }, new CombatRules(), new SeededRandom(1));
        combat.Drop(new HexCoord(2, 0), TestCards.Strike);
        FightSheet sheet = FightSheet.Of(combat, TestCards.OpenField(), 5, ArenaPlace.Plain, 1);
        CombatSession other = sheet.Build(new CombatRules(), c => new[] { TestCards.Strike, TestCards.Parry, TestCards.Bite }.FirstOrDefault(k => k.Id == c.Id), _ => null)!;
        Assert.Equal(TestCards.Strike, other.Litter[new HexCoord(2, 0)].Definition);
        Assert.Equal(combat.Digest(), other.Digest());
    }
}
