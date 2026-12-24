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

    private static readonly GatherNode Rare = new("mist", Profession.Herbalist, 2, "mist_flower", "unknown_plant", 1, 1, 12, HexFeature.None, 1);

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
    public void Gathering_AnUnknownPlant_StillTeaches()
    {
        var crafts = new Crafts();
        var bag = new Inventory();
        var random = new SeededRandom(1);

        GatherResult first = Gathering.Collect(Rare, crafts, bag, random)!;
        Assert.Equal(("unknown_plant", false, true), (first.ItemId, first.Recognized, first.LevelUp));
        Assert.Equal("mist_flower", Gathering.Collect(Rare, crafts, bag, random)!.ItemId);
        Assert.Null(Gathering.Collect(Rare with { UnknownItemId = "", MinLevel = 5 }, crafts, bag, random));
    }

    [Fact]
    public void Nodes_AreStable_AndStandNextToTheirScenery()
    {
        HexCell World(HexCoord c) => new(HexTerrain.Grass, c.Q == 0 ? HexFeature.Trees : HexFeature.None);
        var nodes = new[] { new GatherNode("wood", Profession.Woodcutter, 1, "log", "", 1, 2, 3, HexFeature.Trees, 2) };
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
        Assert.Equal(new[] { ReturnPlace.Hamlet, ReturnPlace.Inn, ReturnPlace.Guild }, poor.Select(o => o.Place));
        Assert.False(poor.Single(o => o.Place == ReturnPlace.Inn).Affordable);
        Assert.True(poor.Count(o => o.Affordable) >= 2);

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
}
