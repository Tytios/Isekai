using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Network;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Saves;
using Isekai.Simulation.Town;
using Isekai.Simulation.World;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>Chez un ami : son monde, mon personnage ; de retour chez moi : mon monde intact, mon personnage grandi.</summary>
public class WorldVisitTests
{
    private static readonly HexCoord Gate = new(9, 4);

    private static SaveGame Home() => new()
    {
        Name = "Chez moi",
        SavedAtUtc = new DateTime(2026, 12, 20, 0, 0, 0, DateTimeKind.Utc),
        Hero = new HeroSave
        {
            Id = "rose",
            Level = 6,
            Gold = 340,
            CellQ = 2,
            CellR = -3,
            Collection = { "strike" },
            Deck = { "strike" },
            Items = { ["wolf_pelt"] = 4 },
            MainHand = "axe",
            QuestsDone = 12,
            Meal = new MealSave("stew", 1100),
        },
        World = new WorldSave
        {
            PlaySeconds = 1000,
            Bestiary = { ["wolf"] = 9 },
            DeadParties = { "Lames grises" },
            Explored = CellRuns.Encode(new[] { new HexCoord(0, 0), new HexCoord(1, 0) }),
            Villages = { ["bourg"] = new VillageSave { Known = true, Visited = true, Standing = 20 } },
        },
        Guild = new GuildSave { RankPoints = 75, Active = { new QuestProgressSave("wolves", 2) } },
    };

    private static SaveGame Friend() => new()
    {
        Name = "Chez l'ami",
        Hero = new HeroSave { Id = "ami", Level = 3, Gold = 5 },
        World = new WorldSave
        {
            PlaySeconds = 9000,
            Bestiary = { ["ogre"] = 1 },
            WokenRuins = { "4,4" },
            Explored = CellRuns.Encode(new[] { new HexCoord(5, 5) }),
            PartyMoods = { ["Aube"] = 30 },
            Gathered = { ["1,1"] = 9500 },
            Villages =
            {
                ["bourg"] = new VillageSave { Known = true, Visited = true, Standing = -15, Board = new QuestBoardSave() },
                ["combe"] = new VillageSave { Known = true },
            },
            Visitors = { ["autre"] = new VisitorSave { Name = "Autre" } },
        },
        Guild = new GuildSave { RankPoints = 10, Active = { new QuestProgressSave("ogres", 1) }, RenewAt = { ["wolves"] = 9900 } },
    };

    private static SaveGame Arrive(VisitorSave? memory = null) => WorldVisit.Enter(Home(), WorldVisit.Show(Friend()), memory, Gate);

    [Fact]
    public void My_hero_enters_the_friends_world_with_everything_that_is_theirs()
    {
        SaveGame visit = Arrive();

        Assert.Equal((6, 340, "axe", 12, 4), (visit.Hero.Level, visit.Hero.Gold, visit.Hero.MainHand, visit.Hero.QuestsDone, visit.Hero.Items["wolf_pelt"]));
        Assert.Equal(75, visit.Guild.RankPoints);
        Assert.Equal(9, visit.World.Bestiary["wolf"]);
        Assert.Equal(Gate, visit.Hero.Cell);

        Assert.Contains("4,4", visit.World.WokenRuins);
        Assert.Empty(visit.World.DeadParties);
        Assert.Equal(9000, visit.World.PlaySeconds);
        Assert.Contains(new HexCoord(5, 5), CellRuns.Decode(visit.World.Explored));
        Assert.DoesNotContain(new HexCoord(1, 0), CellRuns.Decode(visit.World.Explored));
    }

    [Fact]
    public void Nothing_personal_to_the_friend_is_sent_or_inherited()
    {
        SaveGame shown = WorldVisit.Show(Friend());
        Assert.Equal(string.Empty, shown.Hero.Id);
        Assert.Empty(shown.World.Visitors);

        SaveGame visit = Arrive();
        Assert.Empty(visit.Guild.Active);
        Assert.Empty(visit.Guild.RenewAt);
        Assert.Empty(visit.World.PartyMoods);
        Assert.Empty(visit.World.Gathered);
        Assert.False(visit.World.Bestiary.ContainsKey("ogre"));
        Assert.Equal((true, false, 0), (visit.World.Villages["bourg"].Known, visit.World.Villages["bourg"].Visited, visit.World.Villages["bourg"].Standing));
        Assert.NotNull(visit.World.Villages["bourg"].Board);
    }

    [Fact]
    public void Coming_home_keeps_the_gains_and_leaves_my_world_as_it_was()
    {
        SaveGame visit = Arrive();
        SaveGame played = visit with
        {
            Hero = visit.Hero with { Level = 7, Gold = 900, CellQ = 30 },
            World = visit.World with { PlaySeconds = 9050, Bestiary = new Dictionary<string, int> { ["wolf"] = 9, ["ogre"] = 1 }, DeadParties = new List<string> { "Aube" } },
            Guild = visit.Guild with { RankPoints = 120, Active = new List<QuestProgressSave> { new("ogres", 1) } },
        };

        SaveGame home = WorldVisit.Return(Home(), played);

        Assert.Equal((7, 900, 120), (home.Hero.Level, home.Hero.Gold, home.Guild.RankPoints));
        Assert.Equal(1, home.World.Bestiary["ogre"]);
        Assert.Equal(new HexCoord(2, -3), home.Hero.Cell);
        Assert.Equal("Chez moi", home.Name);
        Assert.Equal(new[] { "Lames grises" }, home.World.DeadParties);
        Assert.Equal("wolves", Assert.Single(home.Guild.Active).Id);
        Assert.Equal((1000, 20), (home.World.PlaySeconds, home.World.Villages["bourg"].Standing));
    }

    [Fact]
    public void A_meal_lasts_as_long_whatever_the_worlds_clock_says()
    {
        SaveGame visit = Arrive();
        Assert.Equal(9100, visit.Hero.Meal!.Until);
        SaveGame home = WorldVisit.Return(Home(), visit with { World = visit.World with { PlaySeconds = 9060 } });
        Assert.Equal(1040, home.Hero.Meal!.Until);
    }

    [Fact]
    public void The_friends_world_remembers_me_next_time()
    {
        SaveGame visit = Arrive();
        SaveGame played = visit with
        {
            World = visit.World with
            {
                PartyMoods = new Dictionary<string, int> { ["Aube"] = 5 },
                Gathered = new Dictionary<string, double> { ["2,2"] = 9700 },
                Explored = CellRuns.Encode(new[] { new HexCoord(7, 7) }),
                Villages = visit.World.Villages.ToDictionary(v => v.Key, v => v.Value with { Visited = true, Standing = 8 }),
            },
            Guild = visit.Guild with { Active = new List<QuestProgressSave> { new("ogres", 1) } },
        };

        VisitorSave memory = WorldVisit.Remember(played, "Rose");
        Assert.All(memory.Villages.Values, v => Assert.Null(v.Board));
        SaveGame again = Arrive(memory);

        Assert.Equal("ogres", Assert.Single(again.Guild.Active).Id);
        Assert.Equal((true, 8), (again.World.Villages["bourg"].Visited, again.World.Villages["bourg"].Standing));
        Assert.NotNull(again.World.Villages["bourg"].Board);
        Assert.Equal((5, 9700), (again.World.PartyMoods["Aube"], again.World.Gathered["2,2"]));
        Assert.Superset(new HashSet<HexCoord> { new(5, 5), new(7, 7) }, CellRuns.Decode(again.World.Explored).ToHashSet());
    }

    [Fact]
    public void The_world_and_the_memory_survive_the_trip()
    {
        var sent = new WorldMessage(WorldVisit.Show(Friend()), WorldVisit.Remember(Arrive(), "Rose"), 9, 4);
        var got = Assert.IsType<WorldMessage>(NetCodec.Decode(NetCodec.Encode(sent)));
        Assert.Equal("Rose", got.Memory!.Name);
        Assert.Contains("4,4", got.World.World.WokenRuins);
        Assert.IsType<TraceMessage>(NetCodec.Decode(NetCodec.Encode(new TraceMessage(got.Memory))));

        SaveGame kept = Friend() with { World = Friend().World with { Visitors = new Dictionary<string, VisitorSave> { ["rose"] = got.Memory } } };
        Assert.Equal("Rose", SaveCodec.FromJson(SaveCodec.ToJson(kept))!.World.Visitors["rose"].Name);
    }

    [Fact]
    public void A_hero_fresh_from_creation_is_told_apart()
    {
        Assert.True(new HeroSave().IsNew);
        Assert.False(Home().Hero.IsNew);
    }

    [Fact]
    public void Blessings_FollowTheirOwnHero_AndNeverTheWorld()
    {
        const double day = DayClock.DayLengthSeconds;
        var mine = new Blessings();
        mine.Receive(Boon.Wind, 2, 2 * day);
        var his = new Blessings();
        his.Receive(Boon.Ore, 9, 9 * day);
        var home = new SaveGame { Hero = new HeroSave { Blessings = mine.Capture() }, World = new WorldSave { PlaySeconds = 2 * day } };
        var host = new SaveGame { Hero = new HeroSave { Blessings = his.Capture() }, World = new WorldSave { PlaySeconds = 9 * day, ShrineDays = new() { ["0,0"] = 9 } } };

        SaveGame there = WorldVisit.Enter(home, WorldVisit.Show(host), null, HexCoord.Zero);
        var worn = new Blessings();
        worn.Restore(there.Hero.Blessings);
        Assert.Equal(new[] { Boon.Wind }, worn.Active(there.World.PlaySeconds).Select(b => b.Boon));
        Assert.True(worn.Listens(Boon.Ore, DayClock.Day(9 * day)));
        Assert.Equal(mine.Listens(Boon.Wind, DayClock.Day(2 * day)), worn.Listens(Boon.Wind, DayClock.Day(9 * day)));
        Assert.Empty(there.World.ShrineDays);

        // Reçue là-bas, elle rentre avec lui et s'ajoute à la sienne.
        Assert.True(worn.Receive(Boon.Ore, DayClock.Day(9 * day), 9 * day));
        var back = new Blessings();
        back.Restore(WorldVisit.Return(home, there with { Hero = there.Hero with { Blessings = worn.Capture() } }).Hero.Blessings);
        Assert.Equal(new[] { Boon.Ore, Boon.Wind }, back.Active((2 * day) + 1).Select(b => b.Boon));
    }

    [Fact]
    public void SummitsAreClimbedByEachOne_AndRememberedForTheNextVisit()
    {
        var home = new SaveGame { World = new WorldSave { Climbed = new() { "1,1" } } };
        var host = new SaveGame { World = new WorldSave { Climbed = new() { "0,20" }, SummitHeaps = new() { new() { Ruin = "0,20" } } } };
        SaveGame there = WorldVisit.Enter(home, WorldVisit.Show(host), null, HexCoord.Zero);
        Assert.Empty(there.World.Climbed);
        Assert.Empty(there.World.SummitHeaps);

        there = there with { World = there.World with { Climbed = new() { "3,11" }, SummitHeaps = new() { new() { Ruin = "3,11", Copper = 4 } } } };
        SaveGame again = WorldVisit.Enter(home, WorldVisit.Show(host), WorldVisit.Remember(there, "Ami"), HexCoord.Zero);
        Assert.Equal(new[] { "3,11" }, again.World.Climbed);
        Assert.Equal(4, Assert.Single(again.World.SummitHeaps).Copper);
        Assert.Equal(new[] { "1,1" }, WorldVisit.Return(home, there).World.Climbed);
    }
}
