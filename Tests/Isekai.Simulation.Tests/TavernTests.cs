using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Common;
using Isekai.Simulation.Town;
using Xunit;

namespace Isekai.Simulation.Tests;

public sealed class TavernTests
{
    private static readonly DecorSlot[] Slots = Enumerable.Range(0, 10).Select(i => new DecorSlot($"wall{i}", false, i % 2 == 0 ? 1.6 : 0.9))
        .Concat(Enumerable.Range(0, 6).Select(i => new DecorSlot($"floor{i}", true, 1.5))).ToArray();

    private static readonly DecorItem[] Items =
    {
        new("wolf", DecorTheme.Trophy, false, 0.7), new("stag", DecorTheme.Trophy, false, 0.8), new("boar", DecorTheme.Trophy, false, 0.7), new("bear", DecorTheme.Trophy, false, 0.8),
        new("picture", DecorTheme.Picture, false, 1.3, 3), new("net", DecorTheme.Craft, false, 1.5), new("pans", DecorTheme.Craft, false, 1.2), new("horns", DecorTheme.Trophy, false, 1.2),
        new("shelf", DecorTheme.Craft, false, 1.3), new("wheel", DecorTheme.Craft, false, 0.9), new("lantern", DecorTheme.Craft, false, 0.3, 2),
        new("barrel", DecorTheme.Stock, true, 0.7, 2), new("stack", DecorTheme.Stock, true, 1.5), new("sacks", DecorTheme.Stock, true, 1.3), new("dresser", DecorTheme.Craft, true, 1.5), new("crates", DecorTheme.Stock, true, 1.4),
    };

    private static HallLife Village(int seed) => new(Enumerable.Repeat(new HallSeat(4), 8).ToList(), 0, new SeededRandom(seed)) { HasBoard = false, HasRooms = true, Locals = HallLife.VillageLocals };

    [Fact]
    public void ATavernKeepsItsDecorFromOneVisitToTheNext()
        => Assert.Equal(TavernDecor.Pick(Slots, Items, 12).OrderBy(p => p.Key), TavernDecor.Pick(Slots, Items, 12).OrderBy(p => p.Key));

    [Fact]
    public void TwoTavernsDoNotLookAlike()
    {
        List<string> rooms = Enumerable.Range(0, 20).Select(s => string.Join(",", TavernDecor.Pick(Slots, Items, s).OrderBy(p => p.Key).Select(p => $"{p.Key}={p.Value}"))).ToList();
        Assert.Equal(20, rooms.Distinct().Count());
    }

    [Fact]
    public void EveryTavernHasTrophiesAPictureAndBarrelsAndEverythingFits()
    {
        for (int seed = 0; seed < 100; seed++)
        {
            IReadOnlyDictionary<string, string> decor = TavernDecor.Pick(Slots, Items, seed);
            List<DecorItem> hung = decor.Values.Select(id => Items.First(i => i.Id == id)).ToList();
            Assert.True(hung.Count(i => i.Theme == DecorTheme.Trophy) >= 2);
            Assert.Contains(hung, i => i.Theme == DecorTheme.Picture);
            Assert.Contains(hung, i => i.Theme == DecorTheme.Stock);
            Assert.All(hung.GroupBy(i => i.Id), g => Assert.True(g.Count() <= g.First().Max));
            foreach ((string at, string id) in decor)
            {
                DecorSlot slot = Slots.First(s => s.Id == at);
                DecorItem item = Items.First(i => i.Id == id);
                Assert.True(item.OnFloor == slot.OnFloor && item.Width <= slot.Width);
            }
        }
    }

    [Fact]
    public void ABrawlNeedsACrowdAndALateHour()
    {
        var brawl = new TavernBrawl(new SeededRandom(1));
        brawl.Settle(0);
        Assert.False(brawl.IsDue(10, 21, 30));
        Assert.False(brawl.IsDue(1000, 21, TavernBrawl.MinCrowd - 1));
        Assert.False(brawl.IsDue(1000, 11, 30));
        Assert.True(brawl.IsDue(1000, 21, 30));
        Assert.True(brawl.IsDue(1000, 1, 30));
        brawl.Start(1000);
        Assert.False(brawl.IsDue(1200, 21, 30));
    }

    [Fact]
    public void ABrawlStartsWithABumpAndEndsWithAHandshakeAndARound()
    {
        for (int seed = 0; seed < 100; seed++)
        {
            IReadOnlyList<BrawlBeat> beats = new TavernBrawl(new SeededRandom(seed)).Start(0);
            Assert.Equal(beats.OrderBy(b => b.At), beats);
            Assert.Equal(BrawlMove.Bump, beats[0].Move);
            Assert.Equal((TavernBrawl.Keeper, BrawlMove.Round), (beats[^1].Who, beats[^1].Move));
            Assert.Equal(2, beats.Count(b => b.Move == BrawlMove.Shake));
            double parted = beats.Single(b => b.Move == BrawlMove.Part).At;
            List<BrawlBeat> blows = beats.Where(b => b.Move is BrawlMove.Punch or BrawlMove.Kick).ToList();
            Assert.InRange(blows.Count, 3, 5);
            Assert.All(blows, b => Assert.True(b.At < parted && b.Who != TavernBrawl.Keeper));
            // Chacun donne et reçoit.
            Assert.Equal(2, blows.Select(b => b.Who).Distinct().Count());
        }
    }

    [Fact]
    public void ARoundPutsAMugInFrontOfEveryone()
    {
        var service = new HallService(new SeededRandom(4));
        for (int table = 0; table < 6; table++)
        {
            service.Seated(table, 4, false, 0, served: true);
        }

        Assert.True(service.Round(5) > 0);
        Assert.True(service.Pending);
        while (service.Next(5) is { } task)
        {
            Assert.All(task.Dishes.Values, d => Assert.Equal(Dish.Mug, d));
            service.Done(task, 6);
        }

        Assert.False(service.Pending);
        Assert.Equal(0, service.Round(7));
    }

    [Fact]
    public void ASpilledMugIsReplaced()
    {
        var service = new HallService(new SeededRandom(4));
        service.Seated(0, 4, false, 0, served: true);
        service.Round(1);
        while (service.Next(1) is { } first)
        {
            service.Done(first, 1);
        }

        Assert.False(service.Pending);
        service.Spilled(0, 2, 1);
        Assert.True(service.Pending);
        ServiceTask? task = null;
        for (double now = 2; now < 60 && task is null; now++)
        {
            task = service.Next(now);
        }

        Assert.Equal(Dish.Mug, task!.Dishes[2]);
        service.Spilled(7, 0, 1);
    }

    [Fact]
    public void NobodyComesOrGoesDuringABrawl()
    {
        HallLife life = Village(3);
        life.Settle(0, 20);
        for (double now = 0; now < 600; now += 1)
        {
            life.Postpone(1);
            (IReadOnlyList<HallGroup> arrived, IReadOnlyList<HallGroup> changed, IReadOnlyList<HallGroup> gone) = life.Tick(now, 20);
            Assert.Empty(arrived);
            Assert.Empty(gone);
            Assert.Empty(changed);
        }
    }

    [Fact]
    public void LocalsFillTheTavernByDayAndTravellersAtNight()
    {
        double Share(double hour)
        {
            var groups = new List<HallGroup>();
            for (int seed = 0; seed < 40; seed++)
            {
                HallLife life = Village(seed);
                life.Settle(0, hour);
                groups.AddRange(life.Groups);
            }

            return groups.Count(g => g.IsLocal) / (double)groups.Count;
        }

        Assert.True(Share(12) > 0.8);
        Assert.InRange(Share(21), 0.35, 0.65);
        Assert.True(Share(2) < 0.3);
        var guild = new HallLife(new[] { 4, 4, 4 }, new SeededRandom(2));
        guild.Settle(0, 12);
        Assert.DoesNotContain(guild.Groups, g => g.IsLocal);
    }

    [Theory]
    [InlineData(22, true)]
    [InlineData(13, false)]
    public void TravellersGoUpToBedAtNightAndLocalsGoHome(double hour, bool night)
    {
        HallLife life = Village(9);
        life.Settle(0, hour);
        var left = new List<HallGroup>();
        for (double now = 0; now < 900; now += 1)
        {
            (_, IReadOnlyList<HallGroup> changed, _) = life.Tick(now, hour);
            left.AddRange(changed);
            Assert.All(changed, g => Assert.Equal(night && !g.IsLocal ? HallActivity.GoingUp : HallActivity.Leaving, g.Activity));
        }

        Assert.Equal(night, left.Any(g => g.Activity == HallActivity.GoingUp));
    }

    [Fact]
    public void InTheMorningTravellersComeDownFromTheirRooms()
    {
        HallLife life = Village(5);
        life.Settle(0, 7);
        var arrived = new List<HallGroup>();
        for (double now = 0; now < 900; now += 1)
        {
            arrived.AddRange(life.Tick(now, 7).Arrived);
        }

        Assert.All(arrived, g => Assert.Equal(!g.IsLocal, g.FromRooms));
        Assert.Contains(arrived, g => g.FromRooms);
    }
}
