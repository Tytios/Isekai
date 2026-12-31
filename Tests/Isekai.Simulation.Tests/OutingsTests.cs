using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Living;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>L'expédition : s'enfoncer ou remonter, et ce que coûte une chute.</summary>
public class OutingsTests
{
    private static Dictionary<string, int> Bag(params (string Id, int Count)[] items) => items.ToDictionary(i => i.Id, i => i.Count);

    [Fact]
    public void Ways_AreAlwaysTwoDifferentDangers_AndChangeWithEachOuting()
    {
        var seen = new HashSet<(OutingWay, OutingWay)>();
        for (int number = 1; number <= 40; number++)
        {
            for (int depth = 1; depth <= 5; depth++)
            {
                (OutingWay left, OutingWay right) = Outings.Ways(7, "mill", number, depth);
                Assert.NotEqual(left, right);
                Assert.Equal((left, right), Outings.Ways(7, "mill", number, depth));
                seen.Add((left, right));
            }
        }

        Assert.Equal(6, seen.Count);
    }

    /// <summary>Le passage propre à un donjon est toujours proposé ; l'autre reste une vraie question.</summary>
    [Fact]
    public void ADungeonsOwnWay_IsAlwaysOffered()
    {
        var others = new HashSet<OutingWay>();
        for (int number = 1; number <= 40; number++)
        {
            (OutingWay left, OutingWay right) = Outings.Ways(7, "forge", number, 1, OutingWay.Heat);
            Assert.NotEqual(left, right);
            Assert.Contains(OutingWay.Heat, new[] { left, right });
            others.Add(left == OutingWay.Heat ? right : left);
        }

        Assert.Equal(3, others.Count);
    }

    [Fact]
    public void Toll_BuysAQuietWay_AndPaysNothing()
    {
        Assert.True(Outings.Price(OutingWay.Toll, 18) > 0);
        Assert.Equal(0, Outings.Hoard(18, OutingWay.Toll) + Outings.Finds(OutingWay.Toll) + Outings.Price(OutingWay.Crowd, 18));
        Assert.True(Outings.Crowds(OutingWay.Toll, 2)[0] < Outings.Crowds(OutingWay.Water, 2)[0]);
        Assert.Equal(1, Outings.Crowds(OutingWay.Relief, 2)[0]);
    }

    [Fact]
    public void Floors_AreNewWalls_EachTime()
    {
        DenPlan Plan(int number, OutingWay way) => DenPlan.Dungeon(7, Outings.FloorId("mill", number, 1, way), Outings.StyleOf(way), Outings.Crowds(way, 2));
        Assert.Equal(Outings.Rooms, Plan(1, OutingWay.Crowd).Rooms.Count);
        Assert.Equal(Plan(1, OutingWay.Dark).Pieces, Plan(1, OutingWay.Dark).Pieces);
        Assert.True(Enumerable.Range(1, 12).Select(n => string.Join("|", Plan(n, OutingWay.Dark).Pieces.Select(p => p.Model))).Distinct().Count() > 3);
        Assert.True(Plan(1, OutingWay.Crowd).Rooms.Sum(r => r.Guards.Count) > Plan(1, OutingWay.Water).Rooms.Sum(r => r.Guards.Count));
    }

    [Fact]
    public void Falling_CostsHalfOfWhatWasFound_AndNothingElse()
    {
        var outing = new Outing(1, Bag(("herb", 4), ("potion", 2)), copper: 100);
        Dictionary<string, int> now = Bag(("herb", 7), ("potion", 1), ("ore", 4), ("rare_boots", 1));

        Assert.Equal(new SortedDictionary<string, int> { ["herb"] = 3, ["ore"] = 4, ["rare_boots"] = 1 }, outing.Haul(now));
        (SortedDictionary<string, int> items, int copper) = outing.Lost(now, 141, id => id == "rare_boots");
        Assert.Equal(new SortedDictionary<string, int> { ["herb"] = 2, ["ore"] = 2 }, items);
        Assert.Equal(20, copper);
        Assert.Equal(0, outing.Lost(now, 60, _ => true).Copper);
    }

    [Fact]
    public void GoingDown_KeepsWhatIsAtStake()
    {
        var outing = new Outing(3, Bag(), 0);
        outing.GoDown(OutingWay.Dark);
        outing.Find("blast");
        outing.GoDown(OutingWay.Water);

        Assert.Equal((2, OutingWay.Water), (outing.Depth, outing.Way));
        Assert.Equal(new[] { "blast" }, outing.Cards);
    }

    /// <summary>Le sac resté en bas survit à la sauvegarde ; une vieille partie n'en a pas.</summary>
    [Fact]
    public void TheLostBag_IsSaved()
    {
        var bag = new LostBag(2, Bag(("herb", 3)), 40, new List<string> { "blast" });
        string json = System.Text.Json.JsonSerializer.Serialize(new OutingRecord(4, 3, bag));
        OutingRecord read = System.Text.Json.JsonSerializer.Deserialize<OutingRecord>(json)!;
        Assert.Equal((4, 3, 2, 40, 3), (read.Count, read.Deepest, read.Bag!.Depth, read.Bag.Copper, read.Bag.Items["herb"]));
        Assert.Equal(new[] { "blast" }, read.Bag.Cards);
        Assert.Null(System.Text.Json.JsonSerializer.Deserialize<OutingRecord>("{\"Count\":1,\"Deepest\":1}")!.Bag);
    }

    [Fact]
    public void EachWay_PaysInItsOwnCoin()
    {
        Assert.True(Outings.Hoard(5, OutingWay.Crowd) > Outings.Hoard(5, OutingWay.Dark));
        Assert.True(Outings.Finds(OutingWay.Water) > Outings.Finds(OutingWay.Crowd));
        Assert.True(Outings.RareChance(OutingWay.Dark) > Outings.RareChance(OutingWay.Water));
    }
}
