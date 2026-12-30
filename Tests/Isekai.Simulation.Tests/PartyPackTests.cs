using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Common;
using Isekai.Simulation.Living;
using Isekai.Simulation.Town;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>Le sac et la bourse des aventuriers : ils vendent au prix du jour et n'achètent que ce qu'ils peuvent payer.</summary>
public class PartyPackTests
{
    private static int PriceOf(string id) => id switch { "pelt" => 10, "sword" => 50, "dagger" => 20, _ => 0 };

    [Fact]
    public void Pelts_AreKept_WhenTheMarketIsFull()
    {
        var market = new Market();
        var pack = new PartyPack { Copper = 0 };
        pack.Add("pelt", 30);
        int gain = pack.SellAt(market, PriceOf);

        Assert.InRange(pack.Items["pelt"], 1, 29);
        Assert.Equal(gain, pack.Copper);
        Assert.True(market.Scarcity("pelt") >= 0.5);

        // Une autre ville en veut encore.
        Assert.True(pack.SellAt(new Market(), PriceOf) > 0);
    }

    [Fact]
    public void PoorParty_BuysNothing()
    {
        var market = new Market(normal: new Dictionary<string, double> { ["sword"] = 2 });
        var pack = new PartyPack { Copper = 40 };
        Assert.Empty(pack.BuyAt(market, new[] { new Good("sword", "Épée", 50, Gear: true) }, new SeededRandom(1)));
        Assert.Equal((40, 2), (pack.Copper, market.Stock("sword")));
    }

    [Fact]
    public void Purchase_TakesTheGoods_AndTheMoney()
    {
        var market = new Market(normal: new Dictionary<string, double> { ["sword"] = 2 });
        var pack = new PartyPack { Copper = 200 };
        Assert.Single(pack.BuyAt(market, new[] { new Good("sword", "Épée", 50, Gear: true) }, new SeededRandom(1)));
        Assert.Equal(1, market.Stock("sword"));
        Assert.Equal(150, pack.Copper);
        Assert.Equal(new[] { "sword" }, pack.Gear);
    }

    [Fact]
    public void OldGear_GoesBackOnTheStall()
    {
        var market = new Market();
        var pack = new PartyPack { Copper = 0 };
        pack.Gear.AddRange(new[] { "sword", "sword", "dagger", "sword", "sword" });
        pack.ShedAt(market, PriceOf);
        Assert.Equal(PartyPack.MaxGear, pack.Gear.Count);
        Assert.DoesNotContain("dagger", pack.Gear);
        Assert.Equal(1, market.Stock("dagger"));
        Assert.True(pack.Copper > 0);
    }

    [Fact]
    public void Pack_HasALimit_AndMoneyLeaves()
    {
        var pack = new PartyPack { Copper = 100 };
        pack.Add("pelt", 500);
        Assert.Equal(PartyPack.MaxPieces, pack.Pieces());
        int spent = pack.LiveWell(4);
        Assert.True(spent > 0);
        Assert.Equal(100 - spent, pack.Copper);
    }
}
