using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.AI;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Progression;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>Ce qui distingue les armes : rafales, zones, coups critiques, magie canalisée, combat à distance.</summary>
public class WeaponStyleTests
{
    private static readonly CardDefinition Flurry = new() { Id = "flurry", Name = "Rafale", Cost = 4, Effects = new ICardEffect[] { new DamageEffect(1, Hits: 3) } };
    private static readonly CardDefinition Whirl = new() { Id = "whirl", Name = "Tourbillon", Cost = 6, Targeting = CardTargeting.Self, Effects = new ICardEffect[] { new AreaDamageEffect(5, AreaShape.AroundSelf) } };
    private static readonly CardDefinition Cleave = new() { Id = "cleave", Name = "Fauchage", Cost = 5, Effects = new ICardEffect[] { new AreaDamageEffect(4, AreaShape.Arc) } };
    private static readonly CardDefinition Fireball = new() { Id = "fireball", Name = "Boule de feu", Cost = 6, MinRange = 2, MaxRange = 4, IsMagic = true, Effects = new ICardEffect[] { new AreaDamageEffect(3, AreaShape.AroundTarget) } };
    private static readonly CardDefinition Bolt = new() { Id = "bolt", Name = "Trait", Cost = 4, MaxRange = 4, IsMagic = true, Effects = new ICardEffect[] { new DamageEffect(3) } };

    private static Combatant Fighter(HexCoord at, CardDefinition[] deck, int weapon = 0, int spell = 0, int crit = 0, AiProfile? ai = null, Team team = Team.Players)
        => new(1, "Héros", "hero", team, 1, 30, 10, at, deck, new SeededRandom(1), ai) { WeaponPower = weapon, SpellPower = spell, CritChance = crit };

    private static Combatant Foe(int id, HexCoord at) => new(id, "Monstre", "monster", Team.Monsters, 1, 20, 10, at, new[] { TestCards.Bite }, new SeededRandom(2), new AiProfile());

    private static void Play(CombatSession combat, Combatant who, CardDefinition card, Combatant? target)
        => Assert.True(combat.TryPlayCard(who, TestCards.InHand(who, card), target));

    [Fact]
    public void AFlurryStrikesSeveralTimes_EachHitUsingTheWeapon()
    {
        Combatant hero = Fighter(HexCoord.Zero, new[] { Flurry }, weapon: 1);
        Combatant foe = Foe(2, new HexCoord(1, 0));
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, foe);
        List<DamageDealtEvent> hits = TestCards.Record<DamageDealtEvent>(combat);

        Play(combat, hero, Flurry, foe);

        Assert.Equal(new[] { 2, 2, 2 }, hits.Select(h => h.Damage));
    }

    [Fact]
    public void AWhetstoneSharpensTheWeapon_Once_AndNeverMagic()
    {
        var stone = new CardDefinition { Id = "stone", Name = "Aiguiser", Cost = 1, Kind = CardKind.Skill, Targeting = CardTargeting.Self, Effects = new ICardEffect[] { new SharpenEffect(2) } };
        Combatant hero = Fighter(HexCoord.Zero, new[] { stone, stone });
        Combatant foe = Foe(2, new HexCoord(1, 0));
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, foe);

        Play(combat, hero, stone, null);
        Play(combat, hero, stone, null);

        Assert.Equal(7, combat.PreviewDamage(hero, foe, 5, TestCards.Strike));
        Assert.Equal(5, combat.PreviewDamage(hero, foe, 5, Bolt));
    }

    [Fact]
    public void AWhirlwindHitsEveryFoeAround_AndNoOneFurther()
    {
        Combatant hero = Fighter(HexCoord.Zero, new[] { Whirl });
        Combatant left = Foe(2, new HexCoord(1, 0)), right = Foe(3, new HexCoord(-1, 0)), far = Foe(4, new HexCoord(2, 0));
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, left, right, far);

        Play(combat, hero, Whirl, null);

        Assert.Equal((15, 15, 20), (left.Hp, right.Hp, far.Hp));
    }

    [Fact]
    public void ACleaveReachesTheTargetsNeighbours_OnlyIfTheyAreInContact()
    {
        Combatant hero = Fighter(HexCoord.Zero, new[] { Cleave });
        Combatant target = Foe(2, new HexCoord(1, 0)), beside = Foe(3, new HexCoord(0, 1)), behind = Foe(4, new HexCoord(2, 0));
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, target, beside, behind);

        Play(combat, hero, Cleave, target);

        Assert.Equal((16, 16, 20), (target.Hp, beside.Hp, behind.Hp));
    }

    [Fact]
    public void AFireballSparesTheCastersFriends()
    {
        Combatant hero = Fighter(HexCoord.Zero, new[] { Fireball });
        Combatant target = Foe(2, new HexCoord(3, 0)), beside = Foe(3, new HexCoord(4, 0));
        var friend = new Combatant(5, "Ami", "ally", Team.Players, 1, 20, 10, new HexCoord(2, 0), new[] { TestCards.Strike }, new SeededRandom(3));
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, friend, target, beside);
        // L'allié est entre les deux, mais ne coupe pas la ligne de vue (seul le terrain le fait).
        Play(combat, hero, Fireball, target);

        Assert.Equal((17, 17, 20), (target.Hp, beside.Hp, friend.Hp));
    }

    [Theory]
    [InlineData(0, 3)]
    [InlineData(2, 5)]
    public void MagicWorksWithoutAStaff_ButTheStaffMakesItStronger(int spell, int expected)
    {
        Combatant hero = Fighter(HexCoord.Zero, new[] { Bolt }, weapon: 4, spell: spell);
        Combatant foe = Foe(2, new HexCoord(3, 0));
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, foe);

        Play(combat, hero, Bolt, foe);

        Assert.Equal(20 - expected, foe.Hp);
    }

    [Fact]
    public void ACriticalHitHurtsMore_ButThePreviewNeverPromisesIt()
    {
        Combatant hero = Fighter(HexCoord.Zero, new[] { TestCards.Strike }, crit: 100);
        Combatant foe = Foe(2, new HexCoord(1, 0));
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, foe);
        var planner = new TurnPlanner(combat, hero);
        Assert.True(planner.TryAddCard(TestCards.InHand(hero, TestCards.Strike), foe));
        Assert.Equal(16, planner.Project(foe).Hp);
        List<DamageDealtEvent> hits = TestCards.Record<DamageDealtEvent>(combat);

        planner.Execute();

        Assert.True(hits[0].Critical);
        Assert.Equal(6, hits[0].Damage);
    }

    [Fact]
    public void AMageStepsBackFromMelee_AndStillShoots()
    {
        Combatant mage = Fighter(HexCoord.Zero, new[] { Bolt, Bolt }, ai: new AiProfile { KeepsDistance = true }, team: Team.Adventurers);
        Combatant foe = Foe(2, new HexCoord(1, 0));
        CombatSession combat = TestCards.Start(TestCards.OpenField(), mage, foe);

        MonsterBrain.PlayTurn(combat, mage);

        Assert.True(mage.Position.DistanceTo(foe.Position) >= 2);
        Assert.True(foe.Hp < 20);
    }

    [Fact]
    public void TheAiWhirlsWhenSurrounded()
    {
        Combatant axeman = Fighter(HexCoord.Zero, new[] { Whirl }, ai: new AiProfile { SeeksContact = true }, team: Team.Adventurers);
        Combatant a = Foe(2, new HexCoord(1, 0)), b = Foe(3, new HexCoord(-1, 0));
        CombatSession combat = TestCards.Start(TestCards.OpenField(), axeman, a, b);

        MonsterBrain.PlayTurn(combat, axeman);

        Assert.Equal((15, 15), (a.Hp, b.Hp));
    }

    [Fact]
    public void AFightWhereBothSidesOutblockEachOther_StillEnds()
    {
        var poke = new CardDefinition { Id = "poke", Name = "Piqûre", Cost = 5, Effects = new ICardEffect[] { new DamageEffect(2) } };
        var wall = new CardDefinition { Id = "wall", Name = "Mur", Cost = 5, Kind = CardKind.Skill, Targeting = CardTargeting.Self, Effects = new ICardEffect[] { new BlockEffect(6) } };
        Combatant a = Fighter(HexCoord.Zero, new[] { poke, wall }, ai: new AiProfile { SeeksContact = true });
        Combatant b = new(2, "Garde", "guard", Team.Monsters, 1, 30, 10, new HexCoord(1, 0), new[] { poke, wall }, new SeededRandom(2), new AiProfile { SeeksContact = true });
        CombatSession combat = TestCards.Start(TestCards.OpenField(), a, b);

        for (int turn = 0; turn < 100 && !combat.IsOver; turn++)
        {
            MonsterBrain.PlayTurn(combat, combat.Current!);
        }

        Assert.True(combat.IsOver);
        Assert.True(combat.Round > combat.Rules.FuryAfterRound);
    }

    private static readonly WeaponDefinition Sword = new("sword", "Épée", "sword", EquipSlot.MainHand, false, new[] { "s" });
    private static readonly WeaponDefinition Dagger = new("dagger", "Dague", "dagger", EquipSlot.MainHand, false, new[] { "d" });
    private static readonly WeaponDefinition LeftDagger = new("left", "Dague de main gauche", "dagger", EquipSlot.OffHand, false, new[] { "l" });
    private static readonly WeaponDefinition Tome = new("tome", "Grimoire", "grimoire", EquipSlot.OffHand, false, new[] { "m" });

    [Fact]
    public void AnythingFitsTheLeftHand_AndMagicNeedsNoWeapon()
    {
        var loadout = new Loadout(new[] { Sword, Dagger, LeftDagger, Tome }, new[] { "sword", "dagger", "left", "tome" }, "sword", "tome");

        Assert.False(loadout.IsDead(Loadout.MagicFamily));
        Assert.True(loadout.IsDead("dagger"));
        Assert.True(loadout.Equip("left"));
        Assert.False(loadout.IsDead("dagger"));
        Assert.False(loadout.CanAddToDeck("sword", new[] { "sword", "sword", "sword" }));
    }

    [Fact]
    public void TwoDaggersShareTheirCards_WithoutLimit()
    {
        var loadout = new Loadout(new[] { Dagger, LeftDagger }, new[] { "dagger", "left" }, "dagger", "left");

        Assert.True(loadout.CanAddToDeck("dagger", new[] { "dagger", "dagger", "dagger", "dagger" }));
    }
}
