using System.Linq;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Progression;
using Xunit;

namespace Isekai.Simulation.Tests;

public class ProgressionTests
{
    private static readonly ProgressionRules Rules = new();

    private static HeroProgress NewHero(int level = 1)
        => new(Rules, level, new[] { "strike", "parry", "prepared", "thrust", "lunge" }, new[] { "strike", "parry", "prepared" });

    [Theory]
    [InlineData(0, 1)]
    [InlineData(19, 1)]
    [InlineData(20, 2)]
    [InlineData(99, 3)]
    [InlineData(1000, 5)]
    public void CardLevel_FollowsCumulativeThresholds(int xp, int expected)
        => Assert.Equal(expected, ProgressionRules.LevelFor(xp, Rules.CardLevelThresholds));

    [Fact]
    public void XpMultiplier_RewardsRisk_AndIsCapped()
    {
        Assert.Equal(1f, Rules.XpMultiplier(2, 2));
        Assert.Equal(1.5f, Rules.XpMultiplier(2, 4));
        Assert.Equal(2f, Rules.XpMultiplier(1, 10));
        Assert.Equal(0.05f, Rules.XpMultiplier(10, 1));

        // Plus l'écart se creuse, moins la bête rapporte, sans jamais tomber à rien.
        Assert.Equal(new[] { 1f, 0.8f, 0.55f, 0.35f, 0.2f, 0.1f, 0.05f }, System.Linq.Enumerable.Range(0, 7).Select(gap => Rules.XpMultiplier(10, 10 - gap)));
    }

    [Fact]
    public void DeckSlots_GrowWithCharacterLevel()
    {
        Assert.Equal(3, Rules.DeckSlots(1));
        Assert.Equal(3, Rules.DeckSlots(2));
        Assert.Equal(4, Rules.DeckSlots(3));
        Assert.Equal(5, Rules.DeckSlots(5));
    }

    [Fact]
    public void Deck_RespectsSlotsCollectionAndUniqueness()
    {
        HeroProgress hero = NewHero();

        Assert.False(hero.TrySetDeck(new[] { "strike", "parry", "prepared", "thrust" }));
        Assert.False(hero.TrySetDeck(new[] { "strike", "strike" }));
        Assert.False(hero.TrySetDeck(new[] { "unknown" }));
        Assert.False(hero.TrySetDeck(System.Array.Empty<string>()));
        Assert.True(hero.TrySetDeck(new[] { "thrust", "lunge" }));
        Assert.Equal(new[] { "thrust", "lunge" }, hero.Deck);

        Assert.True(hero.ToggleInDeck("strike"));
        Assert.False(hero.ToggleInDeck("parry"));
        Assert.True(hero.ToggleInDeck("lunge"));
        Assert.Equal(new[] { "thrust", "strike" }, hero.Deck);
    }

    [Fact]
    public void Rewards_GiveXpPerUse_AndFinishingBlowBonus()
    {
        Combatant heroUnit = TestCards.Hero(HexCoord.Zero);
        Combatant monster = TestCards.Monster(new HexCoord(1, 0), hp: 4);
        CombatSession combat = TestCards.Start(TestCards.OpenField(), heroUnit, monster);

        Assert.True(combat.TryPlayCard(heroUnit, TestCards.InHand(heroUnit, TestCards.Parry), heroUnit));
        Assert.True(combat.TryPlayCard(heroUnit, TestCards.InHand(heroUnit, TestCards.Strike), monster));
        Assert.Equal(CombatOutcome.Victory, combat.Outcome);

        CombatRewards rewards = CombatRewards.Compute(combat, heroUnit, Rules);

        Assert.Equal(new CardReward(10, 1), rewards.Cards["parry"]);
        Assert.Equal(new CardReward(20, 1), rewards.Cards["strike"]);
        Assert.Equal(15, rewards.CharacterXp);
        // À trois, chacun a le tiers ; les cartes, elles, ne se partagent pas.
        CombatRewards shared = CombatRewards.Compute(combat, heroUnit, Rules, sharers: 3);
        Assert.Equal(5, shared.CharacterXp);
        Assert.Equal(rewards.Cards, shared.Cards);
    }

    [Fact]
    public void Rewards_CreditPreparedStrikeCard_WithTheKill()
    {
        Combatant heroUnit = TestCards.Hero(HexCoord.Zero);
        Combatant monster = TestCards.Monster(new HexCoord(1, 0), 1, 8, null, TestCards.Bite);
        CombatSession combat = TestCards.Start(TestCards.OpenField(), heroUnit, monster);

        // Le tour finit ; le monstre passe sans bouger, puis le coup part.
        Assert.True(combat.TryPlayCard(heroUnit, TestCards.InHand(heroUnit, TestCards.PreparedBlow), monster));
        combat.EndTurn(heroUnit);
        combat.EndTurn(monster);

        Assert.False(monster.IsAlive);
        Assert.True(combat.CardUses.Single(u => u.Card == TestCards.PreparedBlow).Killed);
    }

    [Fact]
    public void Rewards_IgnoreStatusCards_AndShrinkAgainstWeakMonsters()
    {
        Combatant heroUnit = new(1, "Héros", "hero", Team.Players, 5, 30, 10, HexCoord.Zero,
            new[] { TestCards.Strike, TestCards.SpitStatus }, new Common.SeededRandom(1));
        Combatant monster = TestCards.Monster(new HexCoord(1, 0), level: 1, hp: 30);
        CombatSession combat = TestCards.Start(TestCards.OpenField(), heroUnit, monster);

        Assert.True(combat.TryPlayCard(heroUnit, TestCards.InHand(heroUnit, TestCards.SpitStatus), heroUnit));
        Assert.True(combat.TryPlayCard(heroUnit, TestCards.InHand(heroUnit, TestCards.Strike), monster));

        CombatRewards rewards = CombatRewards.Compute(combat, heroUnit, Rules);

        Assert.False(rewards.Cards.ContainsKey(TestCards.SpitStatus.Id));
        Assert.Equal(2, rewards.Cards["strike"].Xp); // quatre niveaux d'écart : 20 %
        Assert.Equal(0, rewards.CharacterXp);
    }

    [Fact]
    public void Apply_LevelsUpCardsAndCharacter_AndReportsIt()
    {
        HeroProgress hero = NewHero();
        var rewards = new CombatRewards(85, new System.Collections.Generic.Dictionary<string, CardReward>
        {
            ["strike"] = new(25, 2),
            ["parry"] = new(5, 1),
        });

        ProgressReport report = hero.Apply(rewards);

        Assert.Equal(2, hero.Card("strike").Level);
        Assert.Equal(1, hero.Card("parry").Level);
        Assert.Equal(3, hero.Level);
        Assert.Equal(2, report.LevelsGained);
        Assert.Equal(1, report.DeckSlotsGained);
        Assert.Equal(new[] { ("strike", 2) }, report.CardLevelUps);
        Assert.Equal(6, hero.BonusHp);
    }

    [Fact]
    public void Evolve_ReplacesCardInCollectionAndDeck_OnlyAtRequiredLevel()
    {
        HeroProgress hero = NewHero();

        Assert.False(hero.TryEvolve("strike", "piercing", 3));

        hero.Apply(new CombatRewards(0, new System.Collections.Generic.Dictionary<string, CardReward> { ["strike"] = new(50, 5) }));
        Assert.True(hero.TryEvolve("strike", "piercing", 3));

        Assert.Contains("piercing", hero.Collection);
        Assert.DoesNotContain("strike", hero.Collection);
        Assert.Equal("piercing", hero.Deck[0]);
        Assert.Equal(1, hero.Card("piercing").Level);
        Assert.False(hero.TryEvolve("strike", "piercing", 3));
    }

    /// <summary>Les paliers ont été relevés : une ancienne partie garde son niveau, et n'a pas des centaines de points à rattraper.</summary>
    [Fact]
    public void OldSave_KeepsItsLevel_AndStartsItsGauge()
    {
        var rules = new ProgressionRules { CharacterLevelThresholds = new[] { 450, 1200, 2300 } };
        HeroProgress hero = HeroProgress.FromSave(rules, new Saves.HeroSave { Level = 3, Xp = 240 });

        Assert.Equal(3, hero.Level);
        Assert.Equal(1200, hero.Xp);
        Assert.Equal(2300, hero.NextLevelXp);
    }

    [Fact]
    public void StartingLevel_SetsMatchingXp()
    {
        HeroProgress hero = NewHero(level: 2);

        Assert.Equal(2, hero.Level);
        Assert.Equal(30, hero.Xp);
        Assert.Equal(80, hero.NextLevelXp);
        Assert.Equal(3, hero.DeckSlots);
    }

    [Fact]
    public void PiercingDamage_IgnoresBlock()
    {
        var piercing = new Cards.CardDefinition
        {
            Id = "pierce", Name = "Estoc perforant", Cost = 3, Effects = new Cards.ICardEffect[] { new Cards.DamageEffect(3, IgnoresBlock: true) },
        };
        Combatant heroUnit = TestCards.Hero(HexCoord.Zero, piercing);
        Combatant monster = TestCards.Monster(new HexCoord(1, 0), hp: 12);
        CombatSession combat = TestCards.Start(TestCards.OpenField(), heroUnit, monster);
        monster.Block = 5;

        Assert.True(combat.TryPlayCard(heroUnit, TestCards.InHand(heroUnit, piercing), monster));

        Assert.Equal(9, monster.Hp);
    }

    [Fact]
    public void DecisionPointLevels_AddOnePointEach()
    {
        var rules = new ProgressionRules { DecisionPointLevels = new[] { 4, 7 } };
        Assert.Equal(0, rules.BonusDecisionPoints(3));
        Assert.Equal(1, rules.BonusDecisionPoints(4));
        Assert.Equal(2, rules.BonusDecisionPoints(9));
    }

    [Fact]
    public void PastTheSeasonedLevel_ExperienceTakesOverFromEquipment()
    {
        var rules = new ProgressionRules { HpPerLevel = 3, SeasonedLevel = 15, SeasonedHpPerLevel = 7, MasteryPerLevel = 5 };
        Assert.Equal((0, 42, 49, 56), (rules.BonusHp(1), rules.BonusHp(15), rules.BonusHp(16), rules.BonusHp(17)));
        Assert.Equal((0, 5, 25), (rules.Mastery(15), rules.Mastery(16), rules.Mastery(20)));
    }

    [Fact]
    public void Mastery_ScalesTheCard_NotTheFlatBonuses()
    {
        var fighter = new Isekai.Simulation.Combat.Combatant(0, "Héros", "hero", Isekai.Simulation.Combat.Team.Players, 25, 100, 10, default, System.Array.Empty<Isekai.Simulation.Cards.CardDefinition>(), new Isekai.Simulation.Common.SeededRandom(1)) { Mastery = 50, Power = 4 };
        Assert.Equal((3, 15), (fighter.Mastered(2), fighter.Mastered(10)));
    }

    [Fact]
    public void A_card_level_once_earned_survives_slower_rules()
    {
        var slow = new ProgressionRules { CardLevelThresholds = new[] { 240, 660, 1250 } };
        var save = new Isekai.Simulation.Saves.HeroSave { Collection = new() { "a" }, Deck = new() { "a" }, Cards = new() { new Isekai.Simulation.Saves.CardSave("a", 110, 3, 6) } };

        HeroProgress progress = HeroProgress.FromSave(slow, save);

        Assert.Equal((3, 660), (progress.CardLevel("a"), progress.Card("a").Xp));
    }
}
