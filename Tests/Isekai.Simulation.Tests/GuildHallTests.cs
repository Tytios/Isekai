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
    public void UniqueContract_IsNeverTakenByOthers_AndNeverComesBack()
    {
        var once = new QuestDefinition("story", "Le registre", "", QuestKind.Gather, "register", 1, AdventurerRank.F, 10, 10, 10, 60) { Once = true };
        var guild = new Guild(new[] { once }, Thresholds, save: new GuildSave());
        QuestBoard board = Filled(guild);
        Assert.Contains("story", board.Papers);
        Assert.Null(board.TakenByOther(guild, new SeededRandom(1)));

        var bag = new Inventory();
        Assert.True(guild.Accept("story", bag, 0));
        bag.Add("register", 1);
        Assert.False(guild.IsClosed("story"));
        Assert.NotNull(guild.TurnIn("story", bag, 100));
        Assert.True(guild.IsClosed("story"));
        Assert.Equal(QuestStatus.Renewing, guild.StatusOf(once, bag, 1e12));
        Assert.DoesNotContain("story", Filled(guild, 3).Papers);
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

    private static readonly HallSeat[] Room =
    {
        new(4), new(4), new(4), new(2), new(1, SeatKind.Corner), new(1, SeatKind.Corner), new(1, SeatKind.Stool), new(1, SeatKind.Stool), new(1, SeatKind.Stool),
    };

    [Fact]
    public void Hall_HasLoners_StoolDrinkers_AndPeopleReadingTheBoard()
    {
        var life = new HallLife(Room, 3, new SeededRandom(9));
        life.Settle(0, 20);
        int quiet = 0, satFromBoard = 0;
        for (double now = 0; now < 1200; now += 0.5)
        {
            foreach (HallGroup group in life.Tick(now, 20).Changed.Where(g => g.Spot < 0 && g.Activity == HallActivity.Feasting))
            {
                satFromBoard++;
                Assert.Equal(SeatKind.Stool, group.Kind);
            }

            quiet += life.Groups.Any(g => g.Activity == HallActivity.Browsing) ? 0 : 1;
            var seated = life.Groups.Where(g => g.Table >= 0).ToList();
            Assert.Equal(seated.Count, seated.Select(g => g.Table).Distinct().Count());
            Assert.All(seated, g => Assert.Equal(Room[g.Table].Kind, g.Kind));
            Assert.All(seated.Where(g => g.Kind != SeatKind.Table), g => Assert.Equal(1, g.Size));
            var spots = life.Groups.Where(g => g.Spot >= 0).ToList();
            Assert.Equal(spots.Count, spots.Select(g => g.Spot).Distinct().Count());
        }

        Assert.True(satFromBoard > 3, $"{satFromBoard} curieux se sont assis au bar");
        Assert.True(quiet < 240, $"{quiet / 2} s sans personne devant les annonces");
    }

    [Fact]
    public void Hall_LeavesDirtyTablesAlone()
    {
        var life = new HallLife(Room, 0, new SeededRandom(2)) { IsReady = t => t != 0 };
        for (double now = 0; now < 600; now += 0.5)
        {
            life.Tick(now, 20);
            Assert.DoesNotContain(life.Groups, g => g.Table == 0);
        }
    }

    [Fact]
    public void Service_BringsOrders_RefillsThem_ThenClearsTheTable()
    {
        var service = new HallService(new SeededRandom(5));
        IReadOnlyList<Dish> ordered = service.Seated(3, 4, loner: false, now: 0);
        Assert.Contains(ordered, d => d != Dish.None);
        Assert.Null(service.Next(0));
        Assert.Equal(ordered.Select(d => d != Dish.None), Enumerable.Range(0, 4).Select(seat => service.Wants(3, seat)));
        Assert.False(service.Wants(3, 4) || service.Wants(8, 0));
        ServiceTask bring = service.Next(10)!;
        Assert.Equal((ServiceKind.Bring, 3), (bring.Kind, bring.Table));
        Assert.Equal(ordered.Count(d => d != Dish.None), bring.Dishes.Count);
        // Une seule serveuse à la fois pour la même table… mais on ne l'oublie pas.
        Assert.Null(service.Next(11));
        Assert.NotNull(service.Next(11 + HallService.Patience));
        service.Done(bring, 20);
        Assert.Empty(service.Emptied(30));
        Assert.Equal(bring.Dishes.Count, service.Emptied(120).Count);

        service.Left(3, 130);
        Assert.True(service.IsDirty(3));
        Assert.False(service.IsValid(bring));
        ServiceTask clear = service.Next(140)!;
        Assert.Equal(ServiceKind.Clear, clear.Kind);
        service.Done(clear, 150);
        Assert.False(service.IsDirty(3));
        Assert.Null(service.Next(1000));
    }

    [Fact]
    public void Tavern_WithoutABoard_PeopleSimplyGoHome()
    {
        var life = new HallLife(new[] { 4, 4, 2 }, new SeededRandom(2)) { HasBoard = false };
        life.Settle(0, 20);
        var seen = new HashSet<HallActivity>();
        for (int now = 0; now < 1500; now++)
        {
            life.Tick(now, 20);
            seen.UnionWith(life.Groups.Select(g => g.Activity));
        }

        Assert.Equal(new[] { HallActivity.Feasting, HallActivity.Leaving }, seen.Order());
    }

    [Fact]
    public void Service_PeopleAlreadySeated_HaveTheirDishesInFrontOfThem()
    {
        var service = new HallService(new SeededRandom(5));
        IReadOnlyList<Dish> served = service.Seated(1, 4, loner: false, now: 0, served: true);
        Assert.Contains(served, d => d != Dish.None);
        Assert.Null(service.Next(1));
        Assert.Equal(served.Count(d => d != Dish.None), service.Emptied(100).Count);
    }

    [Fact]
    public void Service_SomePeopleOrderNothing_AndTheirTableStaysClean()
    {
        var service = new HallService(new SeededRandom(3));
        int nothing = 0;
        for (int i = 0; i < 400; i++)
        {
            if (service.Seated(0, 1, loner: true, now: i)[0] == Dish.None)
            {
                nothing++;
                Assert.Null(service.Next(i + 20));
                service.Left(0, i);
                Assert.False(service.IsDirty(0));
            }
        }

        Assert.InRange(nothing, 90, 190);
    }

    [Fact]
    public void TornPaper_CountsOnlyOnceSigned_AndGoesBackToItsPin()
    {
        Guild guild = NewGuild(rankPoints: 70);
        QuestBoard board = Filled(guild);
        var bag = new Inventory();
        QuestDefinition quest = Posted(board, guild).First(q => QuestBoard.IsNear(guild.Rank, q.MinRank) && q.Kind == QuestKind.Hunt);
        int slot = board.Papers.ToList().IndexOf(quest.Id);
        Assert.True(board.Tear(quest.Id, guild, bag, 0));
        Assert.Equal(QuestStatus.Unsigned, guild.StatusOf(quest, bag, 0));
        Assert.Empty(guild.RecordKill(quest.TargetId));
        Assert.Equal(0, guild.Progress(quest, bag));
        Assert.Null(guild.TurnIn(quest.Id, bag, 0));

        // L'attente du tampon et la place du papier survivent à une sauvegarde.
        SaveGame save = SaveCodec.FromJson(SaveCodec.ToJson(new SaveGame { Guild = guild.Capture() with { Board = board.Capture() } }))!;
        Assert.True(Assert.Single(save.Guild.Active).Unsigned);
        board = new QuestBoard(save.Guild.Board);

        Assert.True(guild.Sign(quest.Id));
        Assert.False(guild.Sign(quest.Id));
        guild.RecordKill(quest.TargetId);
        Assert.Equal(1, guild.Progress(quest, bag));

        Assert.True(guild.Abandon(quest.Id));
        Assert.Equal(slot, board.Return(quest.Id, guild));
        Assert.Equal(quest.Id, board.Papers[slot]);
    }

    [Fact]
    public void ReturnedPaper_AlwaysFindsAPlace_EvenOnAFullBoard()
    {
        Guild guild = NewGuild();
        QuestBoard board = Filled(guild);
        string id = Posted(board, guild).First(q => q.MinRank == AdventurerRank.F).Id;
        Assert.True(board.Tear(id, guild, new Inventory(), 0));
        foreach (QuestDefinition other in guild.Quests.Where(q => q.Id != id))
        {
            board.Pin(other.Id);
        }

        Assert.DoesNotContain(null, board.Papers);
        AdventurerRank farthest = Posted(board, guild).Max(q => q.MinRank);
        int covered = Posted(board, guild).Count(q => q.MinRank == farthest);
        guild.Abandon(id);
        board.Return(id, guild);
        Assert.Contains(id, board.Papers);
        Assert.Equal(covered - 1, Posted(board, guild).Count(q => q.MinRank == farthest));
    }
}
