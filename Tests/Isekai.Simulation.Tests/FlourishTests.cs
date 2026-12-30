using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Network;
using Isekai.Simulation.World;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>Le geste d'une arme qu'on sort, l'œil du métier au combat, et celui qui se rend.</summary>
public class FlourishTests
{
    private static Combatant Ready(Flourish back, HexCoord? at = null)
    {
        Combatant hero = TestCards.Hero(at ?? HexCoord.Zero, TestCards.Strike);
        hero.HeldName = "Une";
        hero.Reserve = new WeaponSet("Autre", new CardPiles(new[] { TestCards.Strike }, new SeededRandom(3))) { Flourish = back };
        return hero;
    }

    private static readonly HexCoord East = new(1, 0);

    [Theory]
    [InlineData("sword", Flourish.Guard)]
    [InlineData("lance", Flourish.Halt)]
    [InlineData("fists", Flourish.None)]
    public void EachFamily_HasItsOwn(string family, Flourish expected) => Assert.Equal(expected, Flourishes.Of(family));

    [Fact]
    public void ASword_Guards_OnlyOnce()
    {
        Combatant hero = Ready(Flourish.Guard);
        hero.HeldFlourish = Flourish.Guard;
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, TestCards.Monster(new HexCoord(4, 0), hp: 40));
        CombatSession preview = combat.CreatePreview();
        Assert.True(preview.TrySwapWeapon(preview.Combatants[0]));
        Assert.Equal(Flourishes.GuardBlock, preview.Combatants[0].Block);

        Assert.False(hero.HasFlourished);
        Assert.True(combat.TrySwapWeapon(hero));
        Assert.Equal(Flourishes.GuardBlock, hero.Block);
        combat.EndTurn(hero);
        combat.EndTurn(combat.Current!);
        int left = hero.Block;
        Assert.True(combat.TrySwapWeapon(hero));
        Assert.Equal(left, hero.Block);
    }

    [Fact]
    public void AnAxe_ShovesTheNearest_WithoutHurting_AndWaitsForOne()
    {
        Combatant hero = Ready(Flourish.Shove);
        Combatant foe = TestCards.Monster(East, hp: 20);
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, foe);
        Assert.True(combat.TrySwapWeapon(hero));
        Assert.Equal((new HexCoord(2, 0), 20), (foe.Position, foe.Hp));

        Combatant alone = Ready(Flourish.Shove);
        CombatSession empty = TestCards.Start(TestCards.OpenField(), alone, TestCards.Monster(new HexCoord(4, 0)));
        Assert.True(empty.TrySwapWeapon(alone));
        Assert.False(alone.HasFlourished);
    }

    [Fact]
    public void ABow_LeapsBack_ALance_Halts_ADagger_Slips()
    {
        Combatant archer = Ready(Flourish.LeapBack);
        CombatSession combat = TestCards.Start(TestCards.OpenField(), archer, TestCards.Monster(East));
        Assert.True(combat.TrySwapWeapon(archer));
        Assert.Equal(2, archer.Position.DistanceTo(East));

        Combatant spear = Ready(Flourish.Halt);
        Combatant held = TestCards.Monster(new HexCoord(2, 0));
        combat = TestCards.Start(TestCards.OpenField(), spear, held);
        Assert.True(combat.TrySwapWeapon(spear));
        Assert.Equal(1, held.LostDecisionPoints);

        Combatant thief = Ready(Flourish.Slip);
        combat = TestCards.Start(TestCards.OpenField(), thief, TestCards.Monster(new HexCoord(3, 0)));
        int steps = thief.StepsLeft;
        Assert.True(combat.TrySwapWeapon(thief));
        Assert.Equal(steps + 2, thief.StepsLeft);
    }

    private static HexMap With(HexFeature feature, HexCoord at)
    {
        HexMap field = TestCards.OpenField();
        field[at] = new HexCell(HexTerrain.Grass, feature);
        return field;
    }

    [Fact]
    public void ATree_FallsOnEveryone_OnlyFromTheRightSpot()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant near = new(2, "Une", "beast", Team.Monsters, 1, 40, 10, new HexCoord(2, 0), new[] { TestCards.Bite }, new SeededRandom(2), new AiProfile());
        Combatant far = new(3, "Deux", "beast", Team.Monsters, 1, 40, 10, new HexCoord(4, 0), new[] { TestCards.Bite }, new SeededRandom(3), new AiProfile());
        CombatSession combat = TestCards.Start(With(HexFeature.Trees, East), hero, near, far);
        Assert.False(combat.CanTopple(hero, East));
        Assert.False(combat.Sees(HexCoord.Zero, near.Position));

        combat.MarkSpot(HexCoord.Zero, East);
        Assert.Equal(new[] { near, far }, combat.ForecastTopple(HexCoord.Zero, East).Under);
        var plan = new TurnPlanner(combat, hero);
        Assert.True(plan.TryAddTopple(East));
        Assert.Equal(40, near.Hp);

        List<TreeFelledEvent> felled = TestCards.Record<TreeFelledEvent>(combat);
        Assert.True(combat.TryTopple(hero, East));
        Assert.Equal((40 - combat.BoulderDamage(near), 40 - combat.BoulderDamage(far)), (near.Hp, far.Hp));
        Assert.Single(felled);
        Assert.Empty(combat.TradeSpots);
        Assert.True(combat.CanStand(East));
        Assert.True(combat.Sees(HexCoord.Zero, near.Position));
        Assert.False(combat.CanTopple(hero, East));
    }

    [Fact]
    public void ARock_HitsHarder_FromTheRightSpot()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant foe = TestCards.Monster(new HexCoord(3, 0), hp: 60);
        CombatSession combat = TestCards.Start(With(HexFeature.Rock, East), hero, foe);
        Assert.True(combat.CanTopple(hero, East));
        combat.MarkSpot(HexCoord.Zero, East);
        Assert.True(combat.TryTopple(hero, East));
        Assert.Equal(60 - (combat.ShockDamage(foe) * 3), foe.Hp);
    }

    [Fact]
    public void Spots_AreFound_WhereTheFallHasRoom_AndTravel()
    {
        Combatant hero = TestCards.Hero(new HexCoord(-3, 0));
        CombatSession combat = TestCards.Start(With(HexFeature.Trees, HexCoord.Zero), hero, TestCards.Monster(new HexCoord(3, 0)));
        Assert.Null(combat.FindTradeSpot(hero, HexFeature.Rock, new SeededRandom(1)));
        (HexCoord cell, HexCoord anchor) = combat.FindTradeSpot(hero, HexFeature.Trees, new SeededRandom(1))!.Value;
        Assert.Equal((HexCoord.Zero, 1), (anchor, cell.DistanceTo(anchor)));
        combat.MarkSpot(cell, anchor);

        var before = new CombatSession(With(HexFeature.Trees, HexCoord.Zero), new[] { TestCards.Hero(new HexCoord(-3, 0)), TestCards.Monster(new HexCoord(3, 0)) }, new CombatRules(), new SeededRandom(1));
        before.MarkSpot(cell, anchor);
        FightSheet sheet = FightSheet.Of(before, With(HexFeature.Trees, HexCoord.Zero), 5, ArenaPlace.Forest, 1);
        CombatSession there = sheet.Build(new CombatRules(), c => new[] { TestCards.Strike, TestCards.Bite, TestCards.Parry }.FirstOrDefault(k => k.Id == c.Id) ?? TestCards.Strike, _ => null)!;
        Assert.True(there.IsWellPlaced(cell, anchor));
    }

    [Fact]
    public void TheLastOne_Pleads_AndLeavesAlive()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant foe = TestCards.Monster(new HexCoord(3, 0), hp: 20);
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, foe);
        Assert.False(combat.CanPlead(foe));
        combat.DealDamage(hero, foe, 14);
        combat.EndTurn(hero);
        Assert.True(combat.CanPlead(foe));
        Assert.True(combat.TrySpare(foe));
        Assert.Equal((CombatOutcome.Victory, true, true), (combat.Outcome, foe.HasFled, foe.IsAlive));
    }

    [Fact]
    public void Someone_StillStanding_KeepsHimFromPleading()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant foe = new(2, "Une", "beast", Team.Monsters, 1, 20, 10, new HexCoord(3, 0), new[] { TestCards.Bite }, new SeededRandom(2), new AiProfile());
        Combatant rival = new(3, "Deux", "beast", Team.Rivals, 1, 20, 10, new HexCoord(0, 3), new[] { TestCards.Bite }, new SeededRandom(3), new AiProfile());
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, foe, rival);
        combat.DealDamage(hero, foe, 15);
        combat.EndTurn(hero);
        Assert.False(combat.CanPlead(foe));
        // Trois camps : chacun pour soi, et rien n'est fini tant qu'il en reste deux.
        Assert.Contains(rival, combat.EnemiesOf(foe));
        combat.DealDamage(rival, foe, 20);
        Assert.False(combat.IsOver);
        combat.DealDamage(hero, rival, 40);
        Assert.Equal(CombatOutcome.Victory, combat.Outcome);
    }

    [Fact]
    public void Pleas_AreMostlyHonest()
    {
        List<Plea?> drawn = Enumerable.Range(0, 1000).Select(i => Plea.Draw(new SeededRandom(i))).ToList();
        int pleas = drawn.Count(p => p is not null), lies = drawn.Count(p => p is { Lie: true });
        Assert.InRange(pleas, 500, 700);
        Assert.InRange(lies, pleas / 5, pleas / 2);
    }
}
