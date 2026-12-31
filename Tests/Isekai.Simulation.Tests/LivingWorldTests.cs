using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Living;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Saves;
using Isekai.Simulation.Town;
using Isekai.Simulation.World;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>Les populations de monstres : croissance, débordement, alphas, retour.</summary>
public class WildsTests
{
    private static readonly Territory Slimes = new("slime@0,0", "slime", "Slime", "Slimes", new HexCoord(0, 0), 1, 2);
    private static readonly Territory Wolves = new("wolf@6,0", "wolf", "Loup", "Loups", new HexCoord(6, 0), 4, 2);
    private static readonly Territory Dragon = new("dragon@40,0", "dragon", "Dragon", "Dragons", new HexCoord(40, 0), 30, 1, Loner: true);

    private static Wilds New(params Territory[] lands)
    {
        var wilds = new Wilds(7, new WildRules(), new Veterans());
        lands.ToList().ForEach(l => wilds.Settle(l));
        return wilds;
    }

    [Fact]
    public void LeftAlone_AHerdOverflows_ButNeverExplodes()
    {
        Wilds wilds = New(Slimes);
        for (int step = 0; step < 200; step++)
        {
            wilds.Step(step);
        }

        Herd herd = wilds.Herds.Single();
        Assert.True(wilds.Excess(herd) >= 2);
        Assert.True(herd.Population <= wilds.Limit(Slimes));
    }

    /// <summary>« L'autre loup me fait parcourir une grande distance » (retour de l'auteur du 31/12/2026).</summary>
    [Fact]
    public void PromisedGame_ComesBackSoon_ButOnlyIfNoneIsLeftAround()
    {
        var far = new Territory("wolf@60,0", "wolf", "Loup", "Loups", new HexCoord(60, 0), 4, 2);
        Wilds wilds = New(Wolves, far);
        wilds.Beckon("wolf", new HexCoord(0, 0), 22, 1);
        Assert.True(wilds.Of(Wolves.Id)!.ReturnsOn < 0 || wilds.Of(Wolves.Id)!.Population > 0);

        wilds.Fell(Wolves.Id, 1, 100);
        double natural = wilds.Of(Wolves.Id)!.ReturnsOn, away = wilds.Of(far.Id)!.ReturnsOn;
        wilds.Beckon("wolf", new HexCoord(0, 0), 22, 1);
        Assert.True(natural > 1.25);
        Assert.Equal(1.25, wilds.Of(Wolves.Id)!.ReturnsOn);
        Assert.Equal(away, wilds.Of(far.Id)!.ReturnsOn);
        wilds.Step(5);
        Assert.True(wilds.Of(Wolves.Id)!.Population > 0);
    }

    [Theory]
    [InlineData(1, 0, 1.4f)]
    [InlineData(1, 100, 0.6f)]
    [InlineData(2, 0, 0f)]
    [InlineData(5, 10, 0f)]
    [InlineData(5, 40, 1.5f)]
    [InlineData(3, 100, 1f)]
    public void Plants_GrowWhereTheirGathererIsExpected(int level, int distance, float share) => Assert.Equal(share, Gathering.Spread(level, distance), 2);

    [Fact]
    public void Hunters_AlwaysLeaveTwo_AndAnEmptiedLandIsResettled()
    {
        Wilds wilds = New(Slimes, Dragon);
        Herd herd = wilds.Of(Slimes.Id)!;
        wilds.Hunt(herd, 100, 0);
        Assert.Equal(2, herd.Population);

        // Le héros, lui, peut tuer jusqu'au dernier.
        wilds.Fell(Slimes.Id, 0, 2);
        Assert.Equal(0, herd.Population);
        wilds.Step(1);
        Assert.Equal(0, herd.Population);
        for (int step = 2; step < 12; step++)
        {
            wilds.Step(step);
        }

        Assert.True(herd.Population >= 2);

        // Un solitaire se remplace seul, et ne fait pas de petits.
        wilds.Fell(Dragon.Id, 0);
        for (int step = 0; step < 60; step++)
        {
            wilds.Step(step);
        }

        Assert.Equal(1, wilds.Of(Dragon.Id)!.Population);
    }

    [Fact]
    public void AWeakSpeciesThatBeatsAStrongerOne_GetsAnAlpha()
    {
        Wilds wilds = New(Slimes, Wolves);
        var seen = new List<WildEvent>();
        for (int step = 0; step < 4000; step++)
        {
            // Des loups décimés, à côté de slimes trop nombreux.
            wilds.Hunt(wilds.Of(Wolves.Id)!, 10, step / 4.0);
            IReadOnlyList<WildEvent> events = wilds.Step(step);
            seen.AddRange(events);
            if (events.Any(e => e.Crowned && e.Won && e.Herd.Land.Species == "slime"))
            {
                VeteranRecord alpha = wilds.Veterans.Of(Slimes.LairKey)!;
                Assert.True(alpha.Rival);
                Assert.Equal("Loup", alpha.LastVictim);
                Assert.InRange(alpha.Levels, 1, Veterans.MaxLevels);
            }
        }

        Assert.Contains(seen, e => e is { Kind: WildEventKind.Raid, Crowned: true, Won: true } && e.Herd.Land.Species == "slime");
        // Les plus forts qui gagnent n'y gagnent rien : c'est dans l'ordre des choses.
        Assert.DoesNotContain(seen, e => e.Crowned && e.Won && e.Herd.Land.Species == "wolf");
        Assert.All(wilds.Herds, h => Assert.True(h.Population >= 2));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnAlphaFallsWithItsPack_UnlessItCarriesAnAdventurersWeapon(bool armed)
    {
        Wilds wilds = New(Slimes, Wolves);
        wilds.Crown(wilds.Of(Slimes.Id)!, "Loup", rival: true, armed ? new Spoil("sword", "Les Bottes neuves") : null);
        for (int step = 0; step < 4000; step++)
        {
            WildEvent? lost = wilds.Step(step).FirstOrDefault(e => e.Kind == WildEventKind.Raid && e.Won != (e.Herd.Land.Species == "slime"));
            if (lost is not null)
            {
                Assert.Equal(armed, wilds.Veterans.Of(Slimes.LairKey) is not null);
                return;
            }
        }

        Assert.Fail("Les slimes n'ont jamais perdu.");
    }

    [Fact]
    public void NearTheHero_TheRaidIsPlayedForReal_NotComputed()
    {
        Wilds wilds = New(Slimes, Wolves);
        bool announced = false;
        for (int step = 0; step < 200; step++)
        {
            Assert.DoesNotContain(wilds.Step(step, _ => true), e => e.Kind == WildEventKind.Raid);
            announced |= wilds.Of(Slimes.Id)!.RaidOn == Wolves.Id;
        }

        Assert.True(announced);
    }

    [Fact]
    public void TheSameWorld_LivesTheSameLife_AndSurvivesASave()
    {
        Wilds one = New(Slimes, Wolves);
        Wilds two = New(Slimes, Wolves);
        for (int step = 0; step < 90; step++)
        {
            one.Step(step);
            two.Step(step);
        }

        Assert.Equal(one.Capture(), two.Capture());

        var loaded = new Wilds(7, new WildRules(), new Veterans(one.Veterans.Records), one.Capture());
        loaded.Settle(Slimes);
        // Un territoire pas encore redécouvert reste dans la sauvegarde.
        Assert.Equal(one.Capture(), loaded.Capture());
        loaded.Settle(Wolves);
        for (int step = 90; step < 120; step++)
        {
            one.Step(step);
            loaded.Step(step);
        }

        Assert.Equal(one.Capture().Select(h => h.Population), loaded.Capture().Select(h => h.Population));
    }
}

/// <summary>Marchés, marchands, bandits et aventuriers : le monde tient debout tout seul.</summary>
public class LivingWorldTests
{
    private static readonly Good[] Goods =
    {
        new("flour", "Sac de farine", 6, Freight: true),
        new("salt", "Sac de sel", 14, Freight: true),
        new("iron_ore", "Minerai", 2),
        new("tools", "Caisse d'outils", 28, Freight: true),
        new("wolf_pelt", "Peau de loup", 3, Freight: true),
        new("cap", "Coiffe", 20, Gear: true),
    };

    private static Township NewTown(string id, HexCoord cell, Dictionary<string, double> flows, Dictionary<string, double> normal, Dictionary<string, double> local, params Workshop[] shops)
        => new(new TownPlan(id, id, cell, flows, shops), new Market(null, local, normal));

    private static LivingWorld New(int seed = 5, LivingSave? save = null, bool bandits = true)
    {
        Township farm = NewTown("farm", new HexCoord(0, 0), new() { ["flour"] = 5, ["salt"] = -2, ["tools"] = -0.6, ["wolf_pelt"] = -1 },
            new() { ["flour"] = 12, ["salt"] = 6, ["tools"] = 3, ["wolf_pelt"] = 4, ["cap"] = 2 }, new() { ["flour"] = 0.7, ["salt"] = 1.3, ["tools"] = 1.3 });
        Township mine = NewTown("mine", new HexCoord(0, 18), new() { ["salt"] = 5, ["flour"] = -4, ["iron_ore"] = 5 },
            new() { ["salt"] = 12, ["flour"] = 8, ["tools"] = 4, ["iron_ore"] = 8, ["cap"] = 1 }, new() { ["flour"] = 1.4, ["salt"] = 0.7, ["tools"] = 0.75 },
            new Workshop("Garrun, fondeur", "tools", 1, new Dictionary<string, int> { ["iron_ore"] = 3 }, 1.5));
        var world = new LivingWorld(seed, new LivingRules { BanditChance = bandits ? 28 : 0 }, new Veterans(), new[] { farm, mine }, Goods, new[] { new Peddler("jorun", "Jorun"), new Peddler("wilma", "Wilma") }, save)
        {
            LootOf = (species, random) => species == "wolf" ? new[] { ("wolf_pelt", 1) } : Array.Empty<(string, int)>(),
            Weapons = new[] { "sword" },
            Hideout = random => new HexCoord(3, random.Next(6, 12)),
        };
        world.Wilds.Settle(new Territory("slime@4,0", "slime", "Slime", "Slimes", new HexCoord(4, 0), 1, 3));
        world.Wilds.Settle(new Territory("wolf@-5,8", "wolf", "Loup", "Loups", new HexCoord(-5, 8), 3, 3));
        world.Wilds.Settle(new Territory("goblin@5,12", "goblin", "Gobelin", "Gobelins", new HexCoord(5, 12), 2, 4));
        world.Wilds.Settle(new Territory("bear@-8,14", "bear", "Ours", "Ours", new HexCoord(-8, 14), 7, 2));
        return world;
    }

    private static double Day(double day) => day * DayClock.DayLengthSeconds;

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(42)]
    public void ThreeHundredDaysWithoutTheHero_NothingDiesOut_NothingExplodes(int seed)
    {
        LivingWorld world = New(seed);
        double crowdedDays = 0, camps = 0;
        var prices = new List<double>();
        for (int day = 0; day < 300; day++)
        {
            world.Advance(Day(day + 1));
            Assert.All(world.Wilds.Herds, h => Assert.InRange(h.Population, 2, world.Wilds.Limit(h.Land)));
            crowdedDays += world.Wilds.Herds.Average(h => h.Population / (double)world.Wilds.Capacity(h.Land));
            camps += world.Camp is null ? 0 : 1;
            prices.AddRange(world.Towns.SelectMany(t => t.Market.Normal.Keys.Select(t.Market.Scarcity)));
            Assert.All(world.Towns, t => Assert.All(t.Market.Goods, g => Assert.True(t.Market.Exact(g) >= -0.001)));
            Assert.True(world.Notable(new HashSet<string>(), new HashSet<string>()).Count <= world.Rules.MaxPosted);
        }

        Assert.InRange(crowdedDays / 300, 0.6, 1.5);
        Assert.InRange(camps, 15, 250);
        Assert.InRange(prices.Average(), 0.75, 1.4);
    }

    [Fact]
    public void Prices_DifferBetweenTowns_EnoughToPayForTheTrip()
    {
        LivingWorld world = New(bandits: false);
        int worthIt = 0;
        for (int day = 0; day < 60; day++)
        {
            world.Advance(Day(day + 1));
            Market farm = world.Towns[0].Market, mine = world.Towns[1].Market;
            worthIt += mine.SaleValue("flour", 6, 1) > farm.Price("flour", MerchantStore.PriceOf(0, 6)) ? 1 : 0;
            // Sans bouger, en revanche, on ne gagne jamais rien.
            Assert.All(Goods, g => Assert.True(farm.SaleValue(g.Id, g.Price, 1) <= farm.Price(g.Id, MerchantStore.PriceOf(0, g.Price))));
        }

        Assert.True(worthIt >= 20, $"{worthIt} jours");
    }

    [Fact]
    public void Advancing_InOneGo_OrStepByStep_GivesTheSameWorld()
    {
        LivingWorld slow = New(), fast = New();
        slow.Advance(0);
        fast.Advance(0);
        for (double t = 0; t <= Day(12); t += 75)
        {
            slow.Advance(t);
        }

        fast.Advance(Day(12));
        Assert.Equal(SaveCodec.ToJson(Wrap(slow)), SaveCodec.ToJson(Wrap(fast)));
    }

    private static SaveGame Wrap(LivingWorld world) => new() { World = new WorldSave { Living = world.Capture() } };

    [Fact]
    public void Absent_TheWorldLives_ButWhatTheHeroPromisedWaits()
    {
        LivingWorld world = New();
        double day = 0;
        while (world.Camp is null && day < 200)
        {
            day++;
            world.Advance(Day(day));
        }

        BanditCamp camp = world.Camp!;
        Herd hunted = world.Wilds.Herds.First(h => !h.Land.Loner);
        world.Wilds.Crown(hunted, "Loup", rival: true);
        int left = hunted.Population;
        var hands = new HashSet<string> { camp.QuestId, LivingWorld.AlphaPrefix + hunted.Land.Id };
        List<int> others = world.Wilds.Herds.Where(h => h != hunted).Select(h => h.Population).ToList();
        double flour = world.Towns[0].Market.Exact("flour");

        world.Sleep(Day(day + 3), hands);

        Assert.Equal(camp, world.Camp);
        Assert.NotNull(world.Wilds.Veterans.Of(hunted.Land.LairKey));
        Assert.Equal(left, hunted.Population);
        Assert.Equal((int)((day + 3) * 4), world.LastStep);
        // Ailleurs, la vie a continué.
        Assert.True(!others.SequenceEqual(world.Wilds.Herds.Where(h => h != hunted).Select(h => h.Population)) || flour != world.Towns[0].Market.Exact("flour"));
    }

    [Fact]
    public void TheWholeState_SurvivesASave()
    {
        LivingWorld world = New();
        world.Advance(Day(9.3));
        LivingSave saved = SaveCodec.FromJson(SaveCodec.ToJson(Wrap(world)))!.World.Living!;
        LivingWorld loaded = New(save: saved);
        Assert.Equal(SaveCodec.ToJson(Wrap(world)), SaveCodec.ToJson(Wrap(loaded)));
    }

    [Fact]
    public void ACrowdedHerd_BecomesAQuest_ThatOthersSolveIfTheHeroDoesNot()
    {
        LivingWorld world = New(bandits: false);
        world.Advance(0);
        double when = 0;
        Trouble? crowd = null;
        while (crowd is null && when < 40)
        {
            when += 0.25;
            world.Advance(Day(when));
            crowd = world.Notable(new HashSet<string>(), new HashSet<string>()).FirstOrDefault(t => t.Kind == TroubleKind.Crowding);
        }

        Assert.NotNull(crowd);
        Assert.Equal(QuestKind.Hunt, crowd.Quest.Kind);
        Assert.NotEmpty(crowd.Quest.Village);
        Assert.InRange(crowd.Quest.Count, 2, 6);

        // Tant que le héros tient le papier, personne ne lui vole son travail.
        Herd herd = world.Wilds.Of(crowd.Subject)!;
        var mine = new HashSet<string> { crowd.Quest.Id };
        int before = herd.Population;
        world.ResolveByOthers(crowd.Quest.Id, won: true, lost: false, "Compagnie du Gué", 1);
        Assert.True(herd.Population < before);
        Assert.True(herd.Population >= 2);
        world.Advance(Day(when + 0.25), mine);
    }

    [Fact]
    public void ALostParty_LeavesAnArmedAlpha()
    {
        LivingWorld world = New(bandits: false);
        world.Advance(Day(1));
        world.LostHunting("wolf", "Compagnie du Gué", 0, 3);
        VeteranRecord alpha = world.Wilds.Veterans.Records.Values.Single(r => r.Spoil is not null);
        Assert.Equal(new Spoil("sword", "Compagnie du Gué"), alpha.Spoil);
        Trouble trouble = world.Troubles().First(t => t.Kind == TroubleKind.Alpha);
        Assert.Equal(QuestKind.Alpha, trouble.Quest.Kind);
        Assert.Contains("Compagnie du Gué", trouble.Quest.Description);
    }

    [Fact]
    public void AnArtisanOutOfStock_AsksForWhatTheyNeed()
    {
        LivingWorld world = New();
        world.Towns[1].Market.Flow("iron_ore", -100);
        Trouble need = world.Troubles().First(t => t.Kind == TroubleKind.Shortage && t.Subject == "iron_ore");
        Assert.Contains("Garrun", need.Quest.Title);
        Assert.Equal(QuestKind.Gather, need.Quest.Kind);
        // Mieux payé que l'étal.
        Assert.True(need.Quest.RewardGold > world.Towns[1].Market.SaleValue("iron_ore", 2, need.Quest.Count));
    }

    [Fact]
    public void Bandits_MakeMerchantsAfraid_AndTheHeroCanEscortThem()
    {
        LivingWorld world = New();
        double day = 0;
        while (!world.Troubles().Any(t => t.Kind == TroubleKind.Escort) && day < 80)
        {
            day += 0.25;
            world.Advance(Day(day));
        }

        Trouble escort = world.Troubles().First(t => t.Kind == TroubleKind.Escort);
        Assert.True(escort.Quest.MinRank >= AdventurerRank.D);
        var hands = new HashSet<string> { escort.Quest.Id };
        world.Advance(Day(day + 0.9), hands);
        Journey trip = world.DepartWithHero(escort.Quest.Id, Day(day + 0.9))!;
        Assert.True(trip.OnRoad && trip.WithHero);
        Assert.InRange(trip.AmbushAt, 0.2, 0.9);
        int to = trip.To;
        world.SettleAmbush(escort.Quest.Id, saved: true);
        world.EndEscort(escort.Quest.Id, arrived: true, Day(day + 1));
        Assert.Null(world.JourneyFor(escort.Quest.Id));
        Assert.Contains(world.Journeys, j => j.Peddler == trip.Peddler && j.From == to && !j.OnRoad);
    }

    [Fact]
    public void TheRobbedCaravan_FillsTheHoard_AndTheDestroyedLairStaysQuiet()
    {
        LivingWorld world = New();
        double day = 0;
        while ((world.Camp?.Hoard ?? 0) <= 20 && day < 200)
        {
            day += 0.25;
            world.Advance(Day(day), new HashSet<string> { world.Camp?.QuestId ?? "" });
        }

        Assert.True(world.Camp!.Hoard > 20);
        int hoard = world.Camp.Hoard;
        Assert.Equal(hoard, world.DestroyCamp());
        world.Advance(Day(day + 1.75));
        Assert.Null(world.Camp);
    }

    [Fact]
    public void RaisedVillage_JoinsTheRoundOnlyOnceOpen()
    {
        Township New(string id, int q) => NewTown(id, new HexCoord(q, 0), new(), new() { ["salt"] = 6 }, new());
        Township c = New("c", 40);
        c.IsOpen = false;
        var world = new LivingWorld(3, new LivingRules { BanditChance = 0 }, new Veterans(), new[] { New("a", 0), New("b", 20), c }, Goods, new[] { new Peddler("jorun", "Jorun") });
        for (double day = 0; day < 20; day += 0.25)
        {
            world.Advance(Day(day));
            Assert.DoesNotContain(world.Journeys, j => j.To == 2 || j.From == 2);
        }

        c.IsOpen = true;
        var seen = new HashSet<int>();
        for (double day = 20; day < 50; day += 0.25)
        {
            world.Advance(Day(day));
            seen.UnionWith(world.Journeys.Select(j => j.To));
        }

        Assert.Equal(new[] { 0, 1, 2 }, seen.Order());
    }

    [Fact]
    public void Peddler_OnlyFollowsRealRoads()
    {
        Township New(string id, int q) => NewTown(id, new HexCoord(q, 0), new(), new() { ["salt"] = 6 }, new());
        var world = new LivingWorld(3, new LivingRules { BanditChance = 0 }, new Veterans(), new[] { New("a", 0), New("b", 20), New("c", 40) }, Goods, new[] { new Peddler("jorun", "Jorun") })
        {
            // En étoile : b et c ne se touchent pas.
            AreNeighbours = (x, y) => x == 0 || y == 0,
        };
        for (double day = 0; day < 40; day += 0.25)
        {
            world.Advance(Day(day));
            Assert.All(world.Journeys, j => Assert.True(j.From == 0 || j.To == 0));
        }
    }

    [Fact]
    public void TownWithoutBoard_PostsNothing()
    {
        Township quiet = NewTown("quiet", new HexCoord(30, 0), new(), new() { ["salt"] = 6 }, new());
        quiet.HasBoard = false;
        var world = new LivingWorld(3, new LivingRules { BanditChance = 0 }, new Veterans(), new[] { NewTown("a", new HexCoord(0, 0), new(), new() { ["salt"] = 6 }, new()), quiet }, Goods, Array.Empty<Peddler>());
        quiet.Market.Flow("salt", -100);
        Assert.Empty(world.Troubles());
        Assert.Null(world.TownNear(new HexCoord(30, 1)));
        quiet.HasBoard = true;
        Assert.Single(world.Troubles());
    }
}

/// <summary>Quêtes nées du monde dans la guilde.</summary>
public class LivingGuildTests
{
    [Fact]
    public void ARaid_CountsOnce_AndLeavesTheBoardWhenDone()
    {
        var guild = new Guild(Array.Empty<QuestDefinition>(), new[] { 20 });
        QuestDefinition raid = Notices.Lair(new BanditCamp(3, 1, 2, 4, 50, 0)) with { MinRank = AdventurerRank.F };
        var bag = new Inventory();
        guild.Post(raid);
        Assert.True(guild.Accept(raid.Id, bag, 0));
        Assert.Empty(guild.RecordKill("lair_3"));
        Assert.Single(guild.Record(QuestKind.Raid, "lair_3"));
        Assert.NotNull(guild.TurnIn(raid.Id, bag, 0));
        Assert.Empty(guild.Quests);
    }
}
