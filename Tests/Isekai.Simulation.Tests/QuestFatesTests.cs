using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Common;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Saves;
using Isekai.Simulation.Town;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>Quêtes ratées qui reviennent marquées, annonces mensongères, traces sur les mains (§10.6, §10.7).</summary>
public class QuestFatesTests
{
    private static QuestDefinition Quest(string id, AdventurerRank rank = AdventurerRank.F, int count = 2, int real = 0, QuestKind kind = QuestKind.Hunt)
        => new(id, id, string.Empty, kind, "wolf", count, rank, 40, 10, 5, 60) { TrueCount = real };

    [Fact]
    public void Expeditions_ComeBackInEveryPossibleWay()
    {
        var fates = new QuestFates();
        var random = new SeededRandom(5);
        for (int i = 0; i < 300; i++)
        {
            fates.Depart(Quest($"q{i}", AdventurerRank.C), 3, 0, random);
        }

        Assert.Empty(fates.Tick(149));
        IReadOnlyList<Expedition> back = fates.Tick(420);
        Assert.Equal(300, back.Count);
        Assert.Empty(fates.Away);
        Assert.InRange(back.Count(e => e.Succeeds), 110, 180);
        foreach (QuestFate fate in new[] { QuestFate.Wounded, QuestFate.Bereaved, QuestFate.Lost })
        {
            Assert.Contains(back, e => fates.MarkOf(e.QuestId)?.Fate == fate);
        }

        Assert.All(back.Where(e => e.Succeeds), e => Assert.Null(fates.MarkOf(e.QuestId)));
        Assert.All(back.Where(e => !e.Succeeds), e => Assert.Equal(e.Survivors, fates.MarkOf(e.QuestId)!.Survivors));
    }

    [Fact]
    public void HighRanks_AreDeadlier() => Assert.True(QuestFates.SuccessChance(AdventurerRank.S) < QuestFates.SuccessChance(AdventurerRank.F));

    [Fact]
    public void Bounty_RisesWithEachFailure_ThenStops_AndClears()
    {
        var fates = new QuestFates();
        QuestDefinition quest = Quest("q");
        Assert.Equal(40, fates.GoldFor(quest));
        fates.Mark("q", QuestFate.Wounded, 1);
        Assert.Equal(50, fates.GoldFor(quest));
        for (int i = 0; i < 6; i++)
        {
            fates.Mark("q", QuestFate.HeroFell, 1);
        }

        Assert.Equal(70, fates.GoldFor(quest));
        fates.Clear("q");
        Assert.Equal(40, fates.GoldFor(quest));
    }

    [Fact]
    public void Board_HidesQuestsUnderway_AndPrefersMarkedPapers()
    {
        var guild = new Guild(Enumerable.Range(0, 30).Select(i => Quest($"q{i}")), new[] { 100 }, 3);
        var fates = new QuestFates();
        fates.Depart(guild.Quests[0], 2, 0, new SeededRandom(1));
        fates.Mark("q29", QuestFate.Lost, 1);
        fates.Mark("q28", QuestFate.Wounded, 1);
        var board = new QuestBoard();
        board.Refresh(guild, new Inventory(), 0, 0, new SeededRandom(3), fates);
        Assert.DoesNotContain("q0", board.Papers);
        Assert.Contains("q28", board.Papers);
        Assert.Contains("q29", board.Papers);
    }

    [Fact]
    public void Lie_IsDiscoveredOnTheSpot_AndTheLiarPaysForTheWork()
    {
        var guild = new Guild(new[] { Quest("lie", real: 4) }, new[] { 100 }, 3);
        var bag = new Inventory();
        Assert.True(guild.Accept("lie", bag, 0));
        guild.RecordKill("wolf");
        Assert.Empty(guild.DiscoverLies(bag));
        guild.RecordKill("wolf");
        QuestDefinition found = Assert.Single(guild.DiscoverLies(bag));
        Assert.Equal(4, guild.CountOf(found));
        Assert.Empty(guild.DiscoverLies(bag));
        Assert.Equal(QuestStatus.Active, guild.StatusOf(found, bag, 0));

        // Le mensonge découvert survit à une sauvegarde.
        SaveGame save = SaveCodec.FromJson(SaveCodec.ToJson(new SaveGame { Guild = guild.Capture() }))!;
        guild = new Guild(new[] { Quest("lie", real: 4) }, new[] { 100 }, 3, save.Guild);
        Assert.Equal((2, 4), (guild.Progress(found, bag), guild.CountOf(found)));
        guild.RecordKill("wolf");
        guild.RecordKill("wolf");
        Assert.Equal(80, guild.TurnIn("lie", bag, 0)!.Gold);
        Assert.Equal(2, guild.CountOf(found));
    }

    [Fact]
    public void ReturningGroup_KeepsAnEmptySeat()
    {
        var life = new HallLife(new[] { 2, 4 }, new SeededRandom(1));
        HallGroup back = life.Return(0, size: 3, survivors: 2)!;
        Assert.Equal((1, 2, 1, true), (back.Table, back.Size, back.Missing, back.IsSombre));
        Assert.Null(life.Return(0, 3, 0));
        Assert.NotNull(life.Return(0, 3, 3));
        Assert.Null(life.Return(0, 3, 3));
    }

    [Fact]
    public void FatesAndHands_SurviveASaveRoundTrip()
    {
        var fates = new QuestFates();
        fates.Depart(Quest("a"), 3, 10, new SeededRandom(2));
        fates.Mark("b", QuestFate.Bereaved, 7, 3, 2);
        var hands = new HandMarks();
        hands.Scar();
        hands.Soil(0.5, 100);
        hands.Dress(100);
        SaveGame save = SaveCodec.FromJson(SaveCodec.ToJson(new SaveGame { Guild = new GuildSave { Fates = fates.Capture() }, Hero = new HeroSave { Hands = hands.Capture() } }))!;
        var copy = new QuestFates(save.Guild.Fates);
        Assert.Equal(fates.Away, copy.Away);
        Assert.Equal(fates.MarkOf("b"), copy.MarkOf("b"));
        var again = new HandMarks(save.Hero.Hands);
        Assert.Equal((1, 0.5, true), (again.Scars, again.Soot(100), again.IsBandaged(200)));
    }

    [Fact]
    public void Hands_KeepScars_ButSootFadesAndWashes()
    {
        var hands = new HandMarks();
        for (int i = 0; i < 5; i++)
        {
            hands.Scar();
        }

        Assert.Equal(HandMarks.MaxScars, hands.Scars);
        hands.Soil(0.8, 0);
        hands.Soil(0.8, 0);
        Assert.Equal(1, hands.Soot(0));
        Assert.InRange(hands.Soot(HandMarks.SootLifetime / 2), 0.49, 0.51);
        Assert.Equal(0, hands.Soot(HandMarks.SootLifetime * 2));
        hands.Soil(0.8, 0);
        hands.Dress(0);
        hands.Wash();
        Assert.Equal((0, false, 3), (hands.Soot(0), hands.IsBandaged(1), hands.Scars));
    }
}
