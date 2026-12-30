using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Progression;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>Équipement : armes, bouclier, cartes mortes, cartes hybrides.</summary>
public class LoadoutTests
{
    private static readonly WeaponDefinition Sword = new("sword", "Épée", "sword", EquipSlot.MainHand, false, new[] { "s1", "s2", "s3", "s4" });
    private static readonly WeaponDefinition Bow = new("bow", "Arc", "bow", EquipSlot.MainHand, true, new[] { "b1", "b2" });
    private static readonly WeaponDefinition Shield = new("shield", "Bouclier", "shield", EquipSlot.OffHand, false, new[] { "h1", "h2", "h3" });

    private static Loadout NewLoadout(params string[] owned) => new(new[] { Sword, Bow, Shield }, owned, "sword");

    [Fact]
    public void TwoHandedWeapon_FreesTheOffHand_AndRefusesAShield()
    {
        var loadout = NewLoadout("sword", "bow", "shield");
        Assert.True(loadout.Equip("shield"));
        Assert.Equal(new[] { "shield", "sword" }, loadout.EquippedFamilies.Order());

        Assert.True(loadout.Equip("bow"));
        Assert.Null(loadout.OffHand);
        Assert.False(loadout.Equip("shield"));
        Assert.False(loadout.Equip("unknown"));
    }

    [Fact]
    public void OnlyOwnedWeapons_CanBeEquipped()
    {
        var loadout = NewLoadout("sword");
        Assert.False(loadout.Equip("bow"));
        Assert.True(loadout.Acquire("bow"));
        Assert.False(loadout.Acquire("bow"));
        Assert.True(loadout.Equip("bow"));
    }

    [Fact]
    public void Shield_LimitsTheMainWeaponToThreeDeckCards()
    {
        var loadout = NewLoadout("sword", "shield");
        loadout.Equip("shield");

        Assert.True(loadout.CanAddToDeck("sword", new[] { "sword", "sword" }));
        Assert.False(loadout.CanAddToDeck("sword", new[] { "sword", "sword", "sword" }));
        Assert.True(loadout.CanAddToDeck("shield", new[] { "sword", "sword", "sword" }));
        Assert.True(loadout.CanAddToDeck("", new[] { "sword", "sword", "sword" }));
        Assert.False(loadout.CanAddToDeck("bow", new string[0]));
    }

    [Fact]
    public void CardsOfAnUnequippedFamily_AreDead_AndCannotBePlayed()
    {
        var loadout = NewLoadout("sword", "bow");
        loadout.Equip("bow");
        Assert.True(loadout.IsDead("sword"));
        Assert.False(loadout.IsDead(""));
        Assert.True(loadout.IsDead("bow+shield"));

        var dead = new CardDefinition { Id = "s1", Name = "Coup", Cost = 1, IsDead = true, Effects = new ICardEffect[] { new DamageEffect(3) } };
        Combatant hero = TestCards.Hero(HexCoord.Zero, dead);
        Combatant monster = TestCards.Monster(new HexCoord(1, 0));
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, monster);
        Assert.False(combat.CanPlay(hero, hero.Cards.Hand.Single()));
    }

    [Fact]
    public void HybridCard_UnlocksWhenBothFamiliesReachTheLevel()
    {
        var rules = new ProgressionRules { CardLevelThresholds = new[] { 20 } };
        var progress = new HeroProgress(rules, 1, new[] { "s1", "h1" }, new[] { "s1" });
        var hybrid = new HybridCard("sh", "sword", "shield", 2);
        string Family(string id) => id.StartsWith('s') ? "sword" : "shield";

        progress.Apply(new CombatRewards(0, new System.Collections.Generic.Dictionary<string, CardReward> { ["s1"] = new(20, 1) }));
        Assert.Empty(Hybrids.Unlocked(new[] { hybrid }, progress, Family));

        progress.Apply(new CombatRewards(0, new System.Collections.Generic.Dictionary<string, CardReward> { ["h1"] = new(20, 1) }));
        Assert.Equal(new[] { "sh" }, Hybrids.Unlocked(new[] { hybrid }, progress, Family));
    }

    [Fact]
    public void Prune_DropsDeadCards_AndExtraMainHandCardsWithAShield()
    {
        var loadout = NewLoadout("sword", "shield", "bow");
        string Family(string id) => id[0] switch { 's' => "sword", 'b' => "bow", 'h' => "shield", _ => "" };

        loadout.Equip("shield");
        Assert.Equal(new[] { "s1", "s2", "h1", "s3", "x" }, loadout.Prune(new[] { "s1", "s2", "h1", "s3", "s4", "b1", "x" }, Family));

        loadout.Equip("bow");
        Assert.Equal(new[] { "s1", "s2" }, loadout.Prune(new[] { "s1", "s2" }, Family));
    }

    [Fact]
    public void SaveCodec_KeepsTheLoadout()
    {
        var loadout = NewLoadout("sword", "shield");
        loadout.Equip("shield");
        var progress = new HeroProgress(new ProgressionRules(), 1, new[] { "s1" }, new[] { "s1" });
        Saves.HeroSave save = Saves.SaveCodec.Capture(progress, 10, 50, HexCoord.Zero, loadout: loadout);
        Assert.Equal(new[] { "shield", "sword" }, save.Weapons);
        Assert.Equal("sword", save.MainHand);
        Assert.Equal("shield", save.OffHand);
    }

    [Fact]
    public void SecondWeapon_NeedsTheSkill_AndGoesBackToTheBagWithoutIt()
    {
        var dagger = new WeaponDefinition("dagger", "Dague", "dagger", EquipSlot.MainHand, false, new[] { "d1", "d2" });
        var loadout = new Loadout(new[] { Sword, Bow, Shield, dagger }, new[] { "sword", "bow", "shield", "dagger" }, "sword");
        Assert.False(loadout.EquipLeft("dagger"));

        loadout.SetAmbidextrous(true);
        Assert.False(loadout.EquipLeft("sword"));
        Assert.False(loadout.EquipLeft("bow"));
        Assert.True(loadout.EquipLeft("dagger"));
        Assert.True(loadout.HasTwoBlades);
        Assert.Equal(new[] { "dagger", "sword" }, loadout.EquippedFamilies.Order());

        // Un bouclier prend sa place ; il ne compte pas pour une seconde lame.
        Assert.True(loadout.Equip("shield"));
        Assert.False(loadout.HasTwoBlades);

        Assert.True(loadout.EquipLeft("dagger"));
        loadout.SetAmbidextrous(false);
        Assert.Null(loadout.OffHand);
        Assert.Equal("sword", loadout.MainHand?.Id);
    }

    [Fact]
    public void SmallDeck_TakesCardsFromBothWeapons()
    {
        var dagger = new WeaponDefinition("dagger", "Dague", "dagger", EquipSlot.MainHand, false, new[] { "d1", "d2" });
        var loadout = new Loadout(new[] { Sword, dagger }, new[] { "sword", "dagger" }, "dagger", "sword", ambidextrous: true);

        // Trois places, et l'épée apprise en premier : elle ne prend pas tout.
        IReadOnlyList<string> deck = loadout.DeckFor(System.Array.Empty<string>(), new[] { "s1", "s2", "s3", "d1", "d2" }, 3, id => id[0] == 's' ? "sword" : "dagger", id => id != "s2");
        Assert.Contains(deck, id => id[0] == 's');
        Assert.Contains(deck, id => id[0] == 'd');
        Assert.Equal(3, deck.Count);
    }

    [Fact]
    public void LeftWeapon_ChangesHand_WhenTakenInTheRight()
    {
        var dagger = new WeaponDefinition("dagger", "Dague", "dagger", EquipSlot.MainHand, false, new[] { "d1" });
        var loadout = new Loadout(new[] { Sword, dagger }, new[] { "sword", "dagger" }, "sword", "dagger", ambidextrous: true);
        Assert.True(loadout.HasTwoBlades);

        Assert.True(loadout.Equip("dagger"));
        Assert.Equal("dagger", loadout.MainHand?.Id);
        Assert.Null(loadout.OffHand);
    }
}
