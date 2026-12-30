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
    private static readonly QuestDefinition WolfHunt = new("wolves", "Meute", "", QuestKind.Hunt, "wolf", 3, AdventurerRank.D, 40, 50, 25, 60);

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
        // Les points y seraient bientôt, mais il faut aussi avoir rendu cinq quêtes de son rang.
        guild.AddRankPoints(40, Guild.QuestsPerRank - 2);
        Assert.Null(guild.OpenExam);
        Assert.Equal(0.8, guild.RankProgress, 3);
        bag.Add("wolf_pelt", 2);
        guild.Accept("pelts", bag, 0);
        QuestReward? reward = guild.TurnIn("pelts", bag, 0);

        // Les points n'ouvrent que l'épreuve : c'est elle qui fait monter.
        Assert.Equal(AdventurerRank.E, reward?.Exam);
        Assert.Equal((AdventurerRank.F, QuestStatus.Locked), (guild.Rank, guild.StatusOf(WolfHunt, bag, 0)));
        Assert.True(guild.BeginExam(new Isekai.Simulation.Hex.HexCoord(3, -1)));
        Assert.False(guild.BeginExam(default));
        Assert.Null(guild.Promote());
        guild = NewGuild(guild.Capture());
        Assert.Equal((3, -1), (guild.Exam!.Q, guild.Exam.R));
        Assert.True(guild.PassExam());
        Assert.Equal(AdventurerRank.E, guild.Promote());
        Assert.Null(guild.OpenExam);
        Assert.Equal(0, guild.RankQuests);
        Assert.Null(guild.Exam);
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
            // Partie d'avant les épreuves : le rang gagné aux points reste acquis.
            Rank = null,
        };
        SaveGame? restored = SaveCodec.FromJson(SaveCodec.ToJson(new SaveGame { Guild = save }));
        var copy = NewGuild(restored!.Guild);

        Assert.Equal(AdventurerRank.E, copy.Rank);
        Assert.Equal(1, copy.Progress(SlimeHunt, bag));
        Assert.Equal(new[] { "slimes" }, copy.ActiveQuests.Select(q => q.Id));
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
        Assert.Equal(0, purse.Copper);
        Assert.False(Inn.NeedsRest(30, 30, stamina));
    }
}
