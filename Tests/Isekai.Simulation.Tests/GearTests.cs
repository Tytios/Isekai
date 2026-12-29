using System.Collections.Generic;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Progression;
using Xunit;

namespace Isekai.Simulation.Tests;

public class GearTests
{
    private static readonly Dictionary<string, GearDefinition> Known = new()
    {
        ["belt1"] = new("belt1", GearKind.Belt, new GearStats(BeltSlots: 1)),
        ["belt2"] = new("belt2", GearKind.Belt, new GearStats(BeltSlots: 2)),
        ["ring_a"] = new("ring_a", GearKind.Earring, new GearStats(MaxHp: 2)),
        ["ring_b"] = new("ring_b", GearKind.Earring, new GearStats(Power: 1)),
        ["vest"] = new("vest", GearKind.Chest, new GearStats(MaxHp: 5, Armor: 1)),
    };

    private static readonly CardDefinition Potion = new()
    {
        Id = "potion_card", Name = "Potion", Kind = CardKind.Skill, Targeting = CardTargeting.Self, Cost = 3, ItemId = "potion",
        Effects = new ICardEffect[] { new HealEffect(10) },
    };

    private static readonly CardDefinition Poultice = new()
    {
        Id = "poultice_card", Name = "Cataplasme", Kind = CardKind.Skill, Targeting = CardTargeting.Self, Cost = 2, ItemId = "poultice",
        Effects = new ICardEffect[] { new CureStatusEffect(1) },
    };

    [Fact]
    public void Equip_SwapsWithTheBag_AndEarringsFillBothEars()
    {
        var bag = new Inventory(new Dictionary<string, int> { ["belt1"] = 1, ["belt2"] = 1, ["ring_a"] = 2, ["ring_b"] = 1 });
        var outfit = new Outfit(Known);

        Assert.True(outfit.Equip("belt1", bag));
        Assert.True(outfit.Equip("belt2", bag));
        Assert.Equal(1, bag.Count("belt1"));
        Assert.Equal(0, bag.Count("belt2"));

        Assert.True(outfit.Equip("ring_a", bag));
        Assert.True(outfit.Equip("ring_a", bag));
        Assert.Equal(4, outfit.Stats.MaxHp);
        Assert.True(outfit.Equip("ring_b", bag));
        Assert.Equal(1, bag.Count("ring_a"));
        Assert.Equal(new GearStats(MaxHp: 2, Power: 1, BeltSlots: 2), outfit.Stats);

        Assert.False(outfit.Equip("vest", bag));
        Assert.True(outfit.Unequip(WornSlot.Belt, bag));
        Assert.Empty(outfit.Belt);
    }

    [Fact]
    public void Belt_LimitsConsumables_ToItsSlotsAndToTheBag()
    {
        var bag = new Inventory(new Dictionary<string, int> { ["potion"] = 1 });
        var outfit = new Outfit(Known, new Dictionary<WornSlot, string> { [WornSlot.Belt] = "belt2" }, new[] { "potion", "potion", "potion" });

        Assert.Equal(2, outfit.Belt.Count);
        Assert.Equal(new[] { "potion" }, outfit.ReadyForCombat(bag));
        outfit.Detach(0);
        Assert.Null(outfit.Belt[0]);
        outfit.Attach("bandage");
        Assert.Equal("bandage", outfit.Belt[0]);
    }

    [Fact]
    public void BeltCards_AreAlwaysAtHand_OnceEach_OutsideTheHandLimit()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero, TestCards.Strike, TestCards.SpitStatus);
        hero.Cards.SetBelt(new[] { Potion, Poultice });
        hero.Hp = 15;
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, TestCards.Monster(new HexCoord(3, 0)));

        Assert.Equal(2, hero.Cards.Hand.Count);
        CardInstance potion = hero.Cards.Belt[0];
        CardInstance poultice = hero.Cards.Belt[1];
        Assert.True(combat.TryPlayCard(hero, potion, null));
        Assert.Equal(25, hero.Hp);
        Assert.False(combat.TryPlayCard(hero, potion, null));

        Assert.True(combat.TryPlayCard(hero, poultice, null));
        Assert.DoesNotContain(hero.Cards.Hand, c => c.Definition.Kind == CardKind.Status);
        Assert.Empty(hero.Cards.Belt);
        Assert.Empty(CombatRewards.Compute(combat, hero, new ProgressionRules()).Cards);
    }

    [Fact]
    public void PlannedConsumable_LeavesTheRealBeltUntouched()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        hero.Cards.SetBelt(new[] { Potion });
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, TestCards.Monster(new HexCoord(3, 0)));

        var plan = new TurnPlanner(combat, hero);
        Assert.True(plan.TryAddCard(hero.Cards.Belt[0], null));
        Assert.Empty(plan.Ghost.Cards.Belt);
        Assert.Single(hero.Cards.Belt);
    }

    [Fact]
    public void ArmorAndPower_ChangeDamage_ButAHitAlwaysHurts()
    {
        var hero = new Combatant(1, "Héros", "hero", Team.Players, 1, 30, 10, HexCoord.Zero, new[] { TestCards.Strike }, new SeededRandom(1)) { Power = 2, Armor = 9 };
        Combatant monster = TestCards.Monster(new HexCoord(1, 0));
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, monster);

        Assert.Equal(6, combat.PreviewDamage(hero, monster, 4));
        Assert.Equal(1, combat.PreviewDamage(monster, hero, 3));
    }

    [Fact]
    public void Tutorial_WaitsForTheRightAction_AtEachStep()
    {
        var tutorial = new Tutorial();
        Assert.False(tutorial.Record(TutorialAction.WonFight));
        foreach (TutorialAction action in new[] { TutorialAction.Talked, TutorialAction.WonFight, TutorialAction.Talked, TutorialAction.TriedWeapon, TutorialAction.Gathered, TutorialAction.Crafted, TutorialAction.Dressed, TutorialAction.Talked })
        {
            Assert.False(tutorial.IsDone);
            Assert.True(tutorial.Record(action));
        }

        Assert.True(tutorial.IsDone);
        Assert.False(tutorial.Record(TutorialAction.Talked));
    }

    [Fact]
    public void Tutorial_PlainSparring_DoesNotCountAsTryingAnotherWeapon()
    {
        var tutorial = new Tutorial(TutorialStep.TryWeapon);
        Assert.False(tutorial.Record(TutorialAction.WonFight));
        Assert.True(tutorial.Record(TutorialAction.TriedWeapon));
        Assert.Equal(TutorialStep.Gather, tutorial.Step);
        Assert.True(tutorial.HasPassed(TutorialStep.TryWeapon));
        Assert.False(tutorial.HasPassed(TutorialStep.Craft));
    }

    [Theory]
    [InlineData(TutorialStep.Meet, 0)]
    [InlineData(TutorialStep.Spar, 1)]
    [InlineData(TutorialStep.Report, 2)]
    [InlineData(TutorialStep.Gather, 3)]
    [InlineData(TutorialStep.Dress, 4)]
    [InlineData(TutorialStep.Graduate, 5)]
    [InlineData(TutorialStep.Done, 6)]
    [InlineData(TutorialStep.TryWeapon, 7)]
    [InlineData(TutorialStep.Craft, 8)]
    public void TutorialStep_KeepsItsSavedNumber(TutorialStep step, int saved) => Assert.Equal(saved, (int)step);

    [Fact]
    public void Beating_a_real_beast_skips_the_lessons_but_not_the_reward()
    {
        Assert.False(new Tutorial().Prove());
        var eager = new Tutorial(TutorialStep.Spar);
        Assert.True(eager.Prove());
        Assert.Equal(TutorialStep.Graduate, eager.Step);
        Assert.False(eager.Prove());
        Assert.False(new Tutorial(TutorialStep.Done).Prove());
    }
}
