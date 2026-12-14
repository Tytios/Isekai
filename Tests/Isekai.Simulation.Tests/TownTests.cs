using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Saves;
using Isekai.Simulation.Town;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>Village : guilde (quêtes, rang), marchand, auberge.</summary>
public class TownTests
{
    private static readonly QuestDefinition SlimeHunt = new("slimes", "Gelée", "", QuestKind.Hunt, "slime", 2, AdventurerRank.F, 15, 20, 10, 60);
    private static readonly QuestDefinition Pelts = new("pelts", "Peaux", "", QuestKind.Gather, "wolf_pelt", 2, AdventurerRank.F, 20, 10, 10, 60);
    private static readonly QuestDefinition WolfHunt = new("wolves", "Meute", "", QuestKind.Hunt, "wolf", 3, AdventurerRank.E, 40, 50, 25, 60);

    private static Guild NewGuild(GuildSave? save = null, int maxActive = 3)
        => new(new[] { SlimeHunt, Pelts, WolfHunt }, new[] { 20, 60, 150 }, maxActive, save);

    [Fact]
    public void Rank_FollowsThePointThresholds()
    {
        int[] thresholds = { 20, 60, 150 };
        Assert.Equal(AdventurerRank.F, Guild.RankFor(0, thresholds));
        Assert.Equal(AdventurerRank.E, Guild.RankFor(20, thresholds));
        Assert.Equal(AdventurerRank.D, Guild.RankFor(149, thresholds));
        // Au-delà des seuils connus, le rang ne monte plus.
        Assert.Equal(AdventurerRank.C, Guild.RankFor(10_000, thresholds));
    }

    [Fact]
    public void HuntQuest_CountsKillsAfterAcceptance_ThenIsTurnedInForRewards()
    {
        var guild = NewGuild();
        var bag = new Inventory();

        // Un monstre tué avant d'accepter ne compte pas.
        guild.RecordKill("slime");
        Assert.True(guild.Accept("slimes", bag, now: 0));
        Assert.Equal(QuestStatus.Active, guild.StatusOf(SlimeHunt, bag, 0));

        Assert.Empty(guild.RecordKill("wolf"));
        Assert.Empty(guild.RecordKill("slime"));
        Assert.Equal(SlimeHunt, Assert.Single(guild.RecordKill("slime")));
        // Les tués en trop ne dépassent pas l'objectif.
        guild.RecordKill("slime");
        Assert.Equal(2, guild.Progress(SlimeHunt, bag));
        Assert.Equal(QuestStatus.Ready, guild.StatusOf(SlimeHunt, bag, 0));

        QuestReward? reward = guild.TurnIn("slimes", bag, now: 100);
        Assert.Equal(new QuestReward(15, 20, 10, null), reward);
        Assert.Equal(10, guild.RankPoints);
        Assert.Empty(guild.ActiveQuests);
    }

    [Fact]
    public void GatherQuest_TakesTheItemsFromTheBag()
    {
        var guild = NewGuild();
        var bag = new Inventory(new Dictionary<string, int> { ["wolf_pelt"] = 1 });
        Assert.True(guild.Accept("pelts", bag, 0));
        Assert.Equal(QuestStatus.Active, guild.StatusOf(Pelts, bag, 0));
        Assert.Null(guild.TurnIn("pelts", bag, 0));

        bag.Add("wolf_pelt", 2);
        Assert.Equal(QuestStatus.Ready, guild.StatusOf(Pelts, bag, 0));
        Assert.NotNull(guild.TurnIn("pelts", bag, 0));
        Assert.Equal(1, bag.Count("wolf_pelt"));
    }

    [Fact]
    public void TurnedInQuest_ComesBackAfterItsRenewDelay()
    {
        var guild = NewGuild();
        var bag = new Inventory(new Dictionary<string, int> { ["wolf_pelt"] = 2 });
        guild.Accept("pelts", bag, 0);
        guild.TurnIn("pelts", bag, now: 10);

        Assert.Equal(QuestStatus.Renewing, guild.StatusOf(Pelts, bag, 30));
        Assert.Equal(40, guild.RenewsIn(Pelts, 30));
        Assert.False(guild.Accept("pelts", bag, 30));
        Assert.Equal(QuestStatus.Available, guild.StatusOf(Pelts, bag, 70));
        Assert.True(guild.Accept("pelts", bag, 70));
    }

    [Fact]
    public void RankLocksQuests_AndRisingARankIsReported()
    {
        var guild = NewGuild();
        var bag = new Inventory();
        Assert.Equal(QuestStatus.Locked, guild.StatusOf(WolfHunt, bag, 0));
        Assert.False(guild.Accept("wolves", bag, 0));

        guild.Accept("slimes", bag, 0);
        guild.RecordKill("slime");
        guild.RecordKill("slime");
        guild.TurnIn("slimes", bag, 0);
        bag.Add("wolf_pelt", 2);
        guild.Accept("pelts", bag, 0);
        QuestReward? reward = guild.TurnIn("pelts", bag, 0);

        Assert.Equal(AdventurerRank.E, reward?.NewRank);
        Assert.Equal(QuestStatus.Available, guild.StatusOf(WolfHunt, bag, 0));
    }

    [Fact]
    public void ActiveQuests_AreLimited_AndAbandonFreesTheSlot()
    {
        var guild = NewGuild(maxActive: 1);
        var bag = new Inventory();
        Assert.True(guild.Accept("slimes", bag, 0));
        Assert.False(guild.Accept("pelts", bag, 0));
        Assert.True(guild.Abandon("slimes"));
        Assert.Equal(QuestStatus.Available, guild.StatusOf(SlimeHunt, bag, 0));
        Assert.True(guild.Accept("pelts", bag, 0));
    }

    [Fact]
    public void Guild_SurvivesASaveRoundTrip_AndForgetsUnknownQuests()
    {
        var guild = NewGuild();
        var bag = new Inventory();
        guild.Accept("slimes", bag, 0);
        guild.RecordKill("slime");

        GuildSave save = guild.Capture() with
        {
            Active = guild.Capture().Active.Append(new QuestProgressSave("removed_quest", 4)).ToList(),
            RankPoints = 25,
        };
        SaveGame? restored = SaveCodec.FromJson(SaveCodec.ToJson(new SaveGame { Guild = save }));
        var copy = NewGuild(restored!.Guild);

        Assert.Equal(AdventurerRank.E, copy.Rank);
        Assert.Equal(1, copy.Progress(SlimeHunt, bag));
        Assert.Equal(new[] { "slimes" }, copy.ActiveQuests.Select(q => q.Id));
    }

    [Fact]
    public void Merchant_BuysPricedItemsOnly()
    {
        var bag = new Inventory(new Dictionary<string, int> { ["wolf_pelt"] = 3, ["pebble"] = 1 });
        var purse = new Purse(5);
        var prices = new Dictionary<string, int> { ["wolf_pelt"] = 6, ["pebble"] = 0 };

        Assert.Equal(12, Merchant.Sell(bag, purse, "wolf_pelt", 2, prices));
        Assert.Equal(17, purse.Gold);
        Assert.Equal(1, bag.Count("wolf_pelt"));
        Assert.Equal(0, Merchant.Sell(bag, purse, "pebble", 1, prices));
        Assert.Equal(0, Merchant.Sell(bag, purse, "wolf_pelt", 5, prices));
        Assert.Equal(1, bag.Count("pebble"));
    }

    [Fact]
    public void Inn_RestsFully_OnlyIfThePurseCanPay()
    {
        var stamina = new Stamina(new FatigueRules(), current: 10);
        var purse = new Purse(8);
        Assert.Null(Inn.Rest(30, stamina, purse, price: 10));
        Assert.Equal(10, stamina.Current);

        purse.Earn(2);
        Assert.True(Inn.NeedsRest(12, 30, stamina));
        Assert.Equal(30, Inn.Rest(30, stamina, purse, price: 10));
        Assert.Equal(stamina.Max, stamina.Current);
        Assert.Equal(0, purse.Gold);
        Assert.False(Inn.NeedsRest(30, 30, stamina));
    }

    [Fact]
    public void Death_CostsAQuarterOfThePurse()
    {
        var purse = new Purse(43);
        Assert.Equal(10, DeathPenalty.Apply(purse));
        Assert.Equal(33, purse.Gold);
        Assert.Equal(0, DeathPenalty.Apply(new Purse(3)));
    }

    [Fact]
    public void CatchUp_CountsRealTimeSinceTheSave_WithACap()
    {
        var saved = new System.DateTime(2026, 12, 1, 10, 0, 0, System.DateTimeKind.Utc);
        Assert.Equal(600, World.WorldCatchUp.Seconds(saved, saved.AddMinutes(10)));
        Assert.Equal(3600, World.WorldCatchUp.Seconds(saved, saved.AddDays(3)));
        Assert.Equal(0, World.WorldCatchUp.Seconds(saved, saved.AddMinutes(-5)));
        Assert.Equal(0, World.WorldCatchUp.Seconds(default, saved));
    }
}
