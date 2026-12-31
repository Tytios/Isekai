using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Saves;
using Isekai.Simulation.Town;
using Xunit;

namespace Isekai.Simulation.Tests;

public class CraftAndTradeTests
{
    private static readonly Recipe Poultice = new("poultice", Profession.Alchemist, 1, new Dictionary<string, int> { ["herb"] = 2 }, "poultice", Xp: 12);

    private static readonly Recipe Potion = new("potion", Profession.Alchemist, 2, new Dictionary<string, int> { ["herb"] = 3 }, "potion", Station: CraftStation.Workshop, Secret: true, MeritLevel: 4);

    private static readonly GatherNode Rare = new("mist", Profession.Herbalist, 2, "mist_flower", 1, 1, 12, HexFeature.None, 1);

    [Fact]
    public void Craft_UsesIngredients_AndTeachesTheTrade()
    {
        var crafts = new Crafts();
        var bag = new Inventory(new Dictionary<string, int> { ["herb"] = 3 });

        Assert.True(crafts.TryCraft(Poultice, bag, CraftStation.Anywhere));
        Assert.Equal(1, bag.Count("herb"));
        Assert.Equal(1, bag.Count("poultice"));
        Assert.Equal(2, crafts.Level(Profession.Alchemist));
        Assert.Equal(CraftStatus.MissingIngredients, crafts.Check(Poultice, bag, CraftStation.Anywhere));
        Assert.False(crafts.TryCraft(Poultice, bag, CraftStation.Anywhere));
    }

    [Fact]
    public void Forge_OpensOnlyToWhoShowsTheirWork()
    {
        var trial = new MasterTrial(Profession.Blacksmith, 2, "blade");
        var ingot = new Recipe("ingot", Profession.Blacksmith, 1, new Dictionary<string, int> { ["ore"] = 1 }, "ingot", Station: CraftStation.Workshop, NeedsMaster: true);
        var crafts = new Crafts();
        var bag = new Inventory();
        bag.Add("ore", 1);
        bag.Add("blade", 1);

        Assert.Equal(CraftStatus.NeedsMaster, crafts.Check(ingot, bag, CraftStation.Workshop));
        Assert.False(crafts.TryJoin(trial, bag));
        Assert.Equal(1, bag.Count("blade"));

        crafts.Gain(Profession.Blacksmith, 12);
        Assert.True(crafts.TryJoin(trial, bag));
        Assert.Equal(0, bag.Count("blade"));
        Assert.False(crafts.CanJoin(trial, bag));
        Assert.Equal(CraftStatus.Ready, crafts.Check(ingot, bag, CraftStation.Workshop));

        // L'accord du maître se retrouve dans la sauvegarde.
        Assert.True(new Crafts(crafts.Capture(), crafts.Learned).IsAdmitted(Profession.Blacksmith));
    }

    [Fact]
    public void Forge_StaysOpen_ForAVeteranOfAnOlderSave()
    {
        var veteran = new Crafts(new Dictionary<string, int> { ["Blacksmith"] = 4 });
        veteran.AdmitVeteran(Profession.Blacksmith);
        veteran.AdmitVeteran(Profession.Tanner);

        Assert.True(veteran.IsAdmitted(Profession.Blacksmith));
        Assert.False(veteran.IsAdmitted(Profession.Tanner));
    }

    [Fact]
    public void Practice_PaysDoubleTheFirstTime_ThenLessAndLess()
    {
        var easy = new Recipe("easy", Profession.Tanner, 1, new Dictionary<string, int>(), "easy", Xp: 8);
        var crafts = new Crafts();
        Assert.Equal(16, crafts.XpFor(easy));
        Assert.True(crafts.TryCraft(easy, new Inventory(), CraftStation.Anywhere));
        Assert.Equal(16, crafts.Xp(Profession.Tanner));
        Assert.Equal(8, crafts.XpFor(easy));

        // On se lasse d'une pièce trop facile, mais elle apprend toujours un peu.
        crafts.Gain(Profession.Tanner, 30);
        Assert.Equal((3, 4), (crafts.Level(Profession.Tanner), crafts.XpFor(easy)));
        crafts.Gain(Profession.Tanner, 60);
        Assert.Equal((4, 2), (crafts.Level(Profession.Tanner), crafts.XpFor(easy)));

        // Une première fois le reste après une sauvegarde.
        Assert.False(new Crafts(crafts.Capture(), crafts.Learned).IsFirst("easy"));
    }

    [Fact]
    public void Master_TakesHelpOnceADay_AndGivesTheFirstTitle()
    {
        var trial = new MasterTrial(Profession.Sculptor, 2, "figurine", 1, new[] { ("wood", 3), ("fiber", 2) });
        var crafts = new Crafts();
        var bag = new Inventory(new Dictionary<string, int> { ["wood"] = 6, ["fiber"] = 2, ["figurine"] = 1 });

        Assert.Equal(CraftRank.Curious, crafts.Rank(Profession.Sculptor, hasMaster: true));
        Assert.Equal(8, crafts.TryHelp(trial, 4, bag));
        Assert.Equal(3, bag.Count("wood"));
        Assert.Equal(0, crafts.TryHelp(trial, 4, bag));

        var later = new Crafts(crafts.Capture(), crafts.Learned, crafts.CaptureHelp());
        Assert.False(later.CanHelp(trial, 4));
        Assert.Equal(8, later.TryHelp(trial, 5, bag));
        Assert.Equal(0, bag.Count("fiber"));

        // Deux jours à rendre service : assez pour oser montrer son travail.
        Assert.Equal((2, CraftRank.Curious), (later.Level(Profession.Sculptor), later.Rank(Profession.Sculptor, hasMaster: true)));
        Assert.True(later.TryJoin(trial, bag));
        Assert.Equal(CraftRank.Novice, later.Rank(Profession.Sculptor, hasMaster: true));
    }

    [Fact]
    public void GoodGatherer_BringsBackMore()
    {
        var node = new GatherNode("wood", Profession.Woodcutter, 1, "log", 1, 1, 1, HexFeature.None, 1);
        int Total(int xp)
        {
            var bag = new Inventory();
            var crafts = new Crafts(new Dictionary<string, int> { ["Woodcutter"] = xp });
            var random = new SeededRandom(3);
            for (int i = 0; i < 100; i++)
            {
                Gathering.Collect(node, crafts, bag, random);
            }

            return bag.Count("log");
        }

        Assert.Equal(0, Gathering.BonusChance(1, 1));
        Assert.Equal(100, Gathering.BonusChance(6, 1));
        Assert.Equal(200, Total(420));
        Assert.True(Total(0) < Total(100));
    }

    [Fact]
    public void Trader_SellsOnlyItsWares_WhereItServes()
    {
        var bazaar = new Trader("odric", System.Array.Empty<string>(), General: true, new[] { "market" });
        var mage = new Trader("corvin", new[] { "potion" }, General: false, new[] { "market", "home" });
        Trader[] town = { bazaar, mage };

        Assert.True(mage.Carries("potion", town));
        Assert.False(mage.Carries("rope", town));
        Assert.False(bazaar.Carries("potion", town));
        Assert.True(bazaar.Carries("rope", town));
        Assert.True(bazaar.Buys("potion"));
        Assert.False(mage.Buys("rope"));

        ScheduleEntry[] day = { new(7, "ouvre", "market"), new(12, "mange", "tavern"), new(13, "vend", "market"), new(22, "dort", Routine.Bed) };
        Assert.True(bazaar.Serves(Routine.Current(day, 8)));
        Assert.False(bazaar.Serves(Routine.Current(day, 12.5)));
        Assert.False(bazaar.Serves(Routine.Current(day, 3)));
        Assert.Equal(13, bazaar.NextOpening(day, 12.5));
        Assert.Equal(7, bazaar.NextOpening(day, 23));
        Assert.Null(new Trader("x", town[0].Wares, true, new[] { "forge" }).NextOpening(day, 3));
    }

    [Fact]
    public void Deal_CanBeUndone_WhileStandingThere()
    {
        var market = new Market(normal: new Dictionary<string, double> { ["rope"] = 3 });
        var store = new MerchantStore();
        store.Fill(market);
        var bag = new Inventory(new Dictionary<string, int> { ["pelt"] = 4 });
        var purse = new Purse(50);

        Assert.Equal(12, store.Sell(bag, purse, "pelt", 4, 12));
        market.Sold("pelt", 4);
        Assert.True(store.Undo(bag, purse, market));
        Assert.Equal((4, 50, 0), (bag.Count("pelt"), purse.Copper, market.Stock("pelt")));
        Assert.False(store.Undo(bag, purse, market));

        Assert.True(store.Buy(bag, purse, "rope", 5));
        market.Bought("rope", 1);
        Assert.True(store.Undo(bag, purse, market));
        Assert.Equal((0, 50, 3), (bag.Count("rope"), purse.Copper, market.Stock("rope")));

        store.Buy(bag, purse, "rope", 5);
        store.Settle();
        Assert.False(store.Undo(bag, purse, market));
    }

    [Fact]
    public void Expert_PaysBetter_ButNeverMoreThanItSells()
    {
        for (int value = 1; value < 60; value++)
        {
            var market = new Market();
            int paid = market.SaleValue("x", value, 10, Trader.ExpertBonus);
            Assert.True(paid >= market.SaleValue("x", value, 10));
            market.Sold("x", 10);
            int back = 0;
            for (int i = 0; i < 10; i++)
            {
                back += market.Price("x", MerchantStore.PriceOf(0, value));
                market.Bought("x", 1);
            }

            Assert.True(back >= paid, $"valeur {value} : vendu {paid}, racheté {back}");
        }
    }

    [Fact]
    public void SecretRecipe_ComesFromAMaster_ARareRecipe_OrMerit()
    {
        var bag = new Inventory(new Dictionary<string, int> { ["herb"] = 9 });
        var novice = new Crafts();
        Assert.Equal(CraftStatus.Unknown, novice.Check(Potion, bag, CraftStation.Workshop));
        Assert.False(novice.CanApprentice(Potion, 2));

        novice.Gain(Profession.Alchemist, 12);
        Assert.True(novice.CanApprentice(Potion, 2));
        Assert.True(novice.Learn(Potion));
        Assert.False(novice.Learn(Potion));
        Assert.Equal(CraftStatus.WrongPlace, novice.Check(Potion, bag, CraftStation.Camp));
        Assert.Equal(CraftStatus.Ready, novice.Check(Potion, bag, CraftStation.Workshop));

        var expert = new Crafts(new Dictionary<string, int> { ["Alchemist"] = 100, ["Oublié"] = 5 });
        Assert.Equal(4, expert.Level(Profession.Alchemist));
        Assert.True(expert.Knows(Potion));

        var beginnerWithRecipe = new Crafts(learned: new[] { "potion" });
        Assert.Equal(CraftStatus.LevelTooLow, beginnerWithRecipe.Check(Potion, bag, CraftStation.Workshop));
    }

    [Fact]
    public void ARarePlant_ShowsOnlyOnceTheTradeIsLearned()
    {
        var crafts = new Crafts();
        var bag = new Inventory();
        var random = new SeededRandom(1);
        GatherNode common = Rare with { Id = "common", MinLevel = 1, ItemId = "herb" };

        Assert.False(Gathering.Notices(Rare, crafts));
        Assert.Null(Gathering.Collect(Rare, crafts, bag, random));
        Assert.True(Gathering.Collect(common, crafts, bag, random)!.LevelUp);
        Assert.True(Gathering.Notices(Rare, crafts));
        Assert.Equal("mist_flower", Gathering.Collect(Rare, crafts, bag, random)!.ItemId);
        Assert.Equal(new[] { Rare }, Gathering.Revealed(new[] { common, Rare, Rare with { MinLevel = 3 } }, Profession.Herbalist, 1, 2));
    }

    [Fact]
    public void Nodes_AreStable_AndStandNextToTheirScenery()
    {
        HexCell World(HexCoord c) => new(HexTerrain.Grass, c.Q == 0 ? HexFeature.Trees : HexFeature.None);
        var nodes = new[] { new GatherNode("wood", Profession.Woodcutter, 1, "log", 1, 2, 3, HexFeature.Trees, 2) };
        List<HexCoord> found = HexCoord.Range(HexCoord.Zero, 6).Where(c => Gathering.NodeAt(c, World, nodes, 42) is not null).ToList();

        Assert.NotEmpty(found);
        Assert.All(found, c => Assert.Equal(1, System.Math.Abs(c.Q)));
        Assert.Equal(found, HexCoord.Range(HexCoord.Zero, 6).Where(c => Gathering.NodeAt(c, World, nodes, 42) is not null));
    }

    [Fact]
    public void Merchant_HasHisOwnStock_AndResellsWhatHeBought()
    {
        var market = new Market(normal: new Dictionary<string, double> { ["potion"] = 2 });
        var store = new MerchantStore();
        store.Fill(market);
        var bag = new Inventory(new Dictionary<string, int> { ["pelt"] = 3 });
        var purse = new Purse(10);

        Assert.Equal(2, store.Items.Count("potion"));
        int offer = market.SaleValue("pelt", 6, 3);
        Assert.Equal(offer, store.Sell(bag, purse, "pelt", 3, offer));
        Assert.Equal(0, store.Sell(bag, purse, "pelt", 3, offer));
        market.Sold("pelt", 3);
        Assert.Equal(3, store.Items.Count("pelt"));

        Assert.True(store.Buy(bag, purse, "pelt", 5));
        market.Bought("pelt", 1);
        store.Fill(market);
        Assert.Equal(2, store.Items.Count("pelt"));

        // Deux jours plus tard, une partie du bric-à-brac est parti.
        market.Relax(Market.RelaxSeconds);
        store.Fill(market);
        Assert.Equal(0, store.Items.Count("pelt"));
        Assert.Equal(2, store.Items.Count("potion"));
    }

    [Fact]
    public void Death_AlwaysLeavesAFreeWayBack()
    {
        IReadOnlyList<ReturnTerms> poor = DeathReturn.Options(0, 1, 10, healerHelps: false);
        Assert.Equal(new[] { ReturnPlace.Hamlet, ReturnPlace.Guild }, poor.Select(o => o.Place));
        Assert.DoesNotContain(DeathReturn.Options(500, 1, null, healerHelps: false), o => o.Place == ReturnPlace.Inn);
        Assert.Contains(DeathReturn.Options(20, 1, 10, healerHelps: false), o => o.Place == ReturnPlace.Inn && o.GoldCost == 20);

        IReadOnlyList<ReturnTerms> rich = DeathReturn.Options(43, 2, 10, healerHelps: true);
        Assert.Equal(5, rich.Single(o => o.Place == ReturnPlace.Healer).GoldCost);
        Assert.Equal(10, rich.Single(o => o.Place == ReturnPlace.Hamlet).GoldCost);
        Assert.Equal(2, DeathReturn.HealerFee(4, 2));
    }

    [Fact]
    public void Save_KeepsGearTradesAndTutorial()
    {
        var save = new SaveGame
        {
            Hero = new HeroSave { Worn = new Dictionary<WornSlot, string> { [WornSlot.Belt] = "belt" }, Belt = new List<string?> { "potion", null }, Professions = new Crafts(new Dictionary<string, int> { ["Miner"] = 7 }).Capture(), Tutorial = TutorialStep.Gather },
        };
        HeroSave copy = SaveCodec.FromJson(SaveCodec.ToJson(save))!.Hero;

        Assert.Equal("belt", copy.Worn![WornSlot.Belt]);
        Assert.Equal(new string?[] { "potion", null }, copy.Belt);
        Assert.Equal(7, copy.Professions["Miner"]);
        Assert.Equal(TutorialStep.Gather, copy.Tutorial);
        Assert.Null(SaveCodec.FromJson("{}")!.Hero.Worn);
    }

    [Fact]
    public void BuyingSeveralCostsWhatBuyingThemOneByOneWould()
    {
        var market = new Market(new Dictionary<string, double> { ["herb"] = 2 }, normal: new Dictionary<string, double> { ["herb"] = 8 });
        int asked = market.PurchaseValue("herb", 20, 6), paid = 0;
        for (int i = 0; i < 6; i++)
        {
            paid += market.Price("herb", 20);
            market.Bought("herb", 1);
        }

        Assert.Equal(paid, asked);
        Assert.Equal(0, market.PurchaseValue("herb", 20, 0));
    }

    [Fact]
    public void SoldGoods_CanBeBoughtBack_OnlyTheSameDay()
    {
        var market = new Market();
        var store = new MerchantStore();
        var hero = new Inventory();
        var purse = new Purse(0);
        hero.Add("herb", 3);
        store.Open(1);
        int gain = store.Sell(hero, purse, "herb", 2, 8);
        Assert.Equal(8, gain);

        Deal sale = Assert.Single(store.Sales);
        Assert.True(store.BuyBack(sale, hero, purse, market));
        Assert.Equal(3, hero.Count("herb"));
        Assert.Equal(0, purse.Copper);
        Assert.Empty(store.Sales);

        store.Sell(hero, purse, "herb", 1, 4);
        purse.TrySpend(4);
        Assert.False(store.BuyBack(store.Sales[0], hero, purse, market));
        store.Open(2);
        Assert.Empty(store.Sales);
    }

    /// <summary>Le prochain but : ce qui manque le moins, parmi ce que la trouvaille fait avancer.</summary>
    [Fact]
    public void Nearest_PointsAtWhatIsAlmostDone()
    {
        Recipe Make(string id, bool secret, params (string Id, int Count)[] needs) => new(id, Profession.Blacksmith, 1, needs.ToDictionary(n => n.Id, n => n.Count), id, Secret: secret);
        Recipe axe = Make("axe", false, ("fang", 3), ("ore", 2)), boots = Make("boots", false, ("fang", 9)), hat = Make("hat", false, ("cloth", 1)), rune = Make("rune", true, ("fang", 1));
        var crafts = new Crafts();
        var bag = new Inventory();
        bag.Add("fang", 3);
        bag.Add("ore", 1);
        Assert.Equal((axe, "ore", 1), crafts.Nearest(new[] { boots, hat, axe, rune }, bag, new[] { "fang" }));
        bag.Add("ore", 1);
        Assert.Null(crafts.Nearest(new[] { axe }, bag, new[] { "fang" })!.Value.Lacks);
        Assert.Null(crafts.Nearest(new[] { hat }, bag, new[] { "fang" }));
    }
}
