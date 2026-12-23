using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Common;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Saves;
using Isekai.Simulation.Town;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>Hall de la guilde : tableau de quêtes et allées et venues.</summary>
public class GuildHallTests
{
    private static readonly int[] Thresholds = { 20, 60, 150, 300, 600, 1000 };

    /// <summary>Quatre quêtes par rang, de F à S.</summary>
    private static Guild NewGuild(int rankPoints = 0)
        => new(
            Enumerable.Range(0, 28).Select(i => new QuestDefinition($"q{i}", $"Quête {i}", "", QuestKind.Hunt, "slime", 1, (AdventurerRank)(i / 4), 10, 10, 10, 60)),
            Thresholds,
            save: new GuildSave { RankPoints = rankPoints });

    private static QuestBoard Filled(Guild guild, int seed = 1)
    {
        var board = new QuestBoard();
        board.Refresh(guild, new Inventory(), day: 0, now: 0, new SeededRandom(seed));
        return board;
    }

    private static List<QuestDefinition> Posted(QuestBoard board, Guild guild)
        => board.Papers.OfType<string>().Select(id => guild.Quests.Single(q => q.Id == id)).ToList();

    [Theory]
    [InlineData(0, new[] { AdventurerRank.F, AdventurerRank.E })]
    [InlineData(70, new[] { AdventurerRank.E, AdventurerRank.D, AdventurerRank.C })]
    [InlineData(5000, new[] { AdventurerRank.A, AdventurerRank.S })]
    public void FullBoard_HasSeveralQuestsOfEachNearRank(int points, AdventurerRank[] near)
    {
        Guild guild = NewGuild(points);
        for (int seed = 0; seed < 20; seed++)
        {
            List<QuestDefinition> papers = Posted(Filled(guild, seed), guild);
            Assert.Equal(QuestBoard.Capacity, papers.Count);
            Assert.Equal(papers.Count, papers.Distinct().Count());
            Assert.All(near, rank => Assert.True(papers.Count(q => q.MinRank == rank) >= QuestBoard.PerNearRank));
        }
    }

    [Fact]
    public void Board_IsFilledOncePerDay()
    {
        Guild guild = NewGuild();
        QuestBoard board = Filled(guild);
        string torn = board.Papers.OfType<string>().First();
        board.Remove(torn);
        Assert.False(board.Refresh(guild, new Inventory(), 0, 500, new SeededRandom(2)));
        Assert.DoesNotContain(torn, board.Papers);
        Assert.True(board.Refresh(guild, new Inventory(), 1, 1200, new SeededRandom(2)));
        Assert.DoesNotContain(null, board.Papers);
    }

    [Fact]
    public void Others_NeverTakeTheLastPaperOfANearRank()
    {
        Guild guild = NewGuild(rankPoints: 70);
        QuestBoard board = Filled(guild);
        var random = new SeededRandom(3);
        int taken = 0;
        while (board.TakenByOther(guild, random) is { } paper)
        {
            Assert.Null(board.Papers[paper.Slot]);
            taken++;
        }

        Assert.Equal(QuestBoard.Capacity - 3, taken);
        Assert.Equal(new[] { AdventurerRank.E, AdventurerRank.D, AdventurerRank.C }, Posted(board, guild).Select(q => q.MinRank).Order());
    }

    [Fact]
    public void Hero_TearsOnlyQuestsWithinOneRank()
    {
        Guild guild = NewGuild(rankPoints: 70);
        QuestBoard board = Filled(guild);
        var bag = new Inventory();
        board.Remove(Posted(board, guild)[0].Id);
        board.Pin("q0");
        board.Remove(Posted(board, guild).First(q => q.Id != "q0").Id);
        board.Pin("q27");

        Assert.False(board.Tear("q0", guild, bag, 0));
        Assert.False(board.Tear("q27", guild, bag, 0));
        Assert.Contains("q0", board.Papers);
        string near = Posted(board, guild).First(q => q.MinRank == AdventurerRank.D).Id;
        Assert.True(board.Tear(near, guild, bag, 0));
        Assert.DoesNotContain(near, board.Papers);
        Assert.Contains(guild.ActiveQuests, q => q.Id == near);
        Assert.False(board.Tear(near, guild, bag, 0));
    }

    [Fact]
    public void Board_SurvivesASaveRoundTrip_WithItsHoles()
    {
        Guild guild = NewGuild();
        QuestBoard board = Filled(guild);
        board.TakenByOther(guild, new SeededRandom(1));
        SaveGame save = SaveCodec.FromJson(SaveCodec.ToJson(new SaveGame { Guild = new GuildSave { Board = board.Capture() } }))!;
        var copy = new QuestBoard(save.Guild.Board);
        Assert.Equal(board.Papers, copy.Papers);
        Assert.Equal(0, copy.Day);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(799, 0)]
    [InlineData(801, 1)]
    [InlineData(2001, 2)]
    public void Day_ChangesAtMidnight(double playSeconds, int expected) => Assert.Equal(expected, DayClock.Day(playSeconds));

    [Fact]
    public void Hall_IsBusierInTheEvening_AndGroupsComeAndGo()
    {
        var life = new HallLife(new[] { 4, 4, 3, 2, 4 }, new SeededRandom(4));
        life.Settle(0, hour: 3);
        int dawn = life.Groups.Count;
        life.Settle(0, hour: 20);
        Assert.True(life.Groups.Count > dawn);

        int arrived = 0, gone = 0, atBoard = 0;
        for (double now = 0; now < 900; now += 0.5)
        {
            var step = life.Tick(now, 20);
            arrived += step.Arrived.Count;
            gone += step.Gone.Count;
            atBoard += step.Changed.Count(g => g.Activity == HallActivity.AtBoard);
            // Jamais deux groupes à la même table, ni plus de monde que de places.
            Assert.Equal(life.Groups.Count, life.Groups.Select(g => g.Table).Distinct().Count());
            Assert.True(life.Groups.Count(g => g.Activity == HallActivity.AtBoard) <= 1);
            Assert.All(life.Groups, g => Assert.InRange(g.Size, 2, new[] { 4, 4, 3, 2, 4 }[g.Table]));
        }

        Assert.True(arrived > 5 && gone > 5 && atBoard > 5, $"{arrived} arrivées, {gone} départs, {atBoard} passages au tableau");
    }
}
