using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Common;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Saves;
using Isekai.Simulation.Town;
using Isekai.Simulation.World;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>Marché, quêtes nées en cours de partie, nouveaux groupes.</summary>
public class WorldDirectorTests
{
    private static readonly QuestDefinition Cull = new("cull_wolf", "Loups", "", QuestKind.Hunt, "wolf", 3, AdventurerRank.F, 10, 10, 2, 0) { Village = "croisee" };

    [Fact]
    public void Market_PriceFallsWhenFlooded_RisesWhenScarce_AndRecovers()
    {
        var market = new Market();
        Assert.Equal(10, market.Price("pelt", 10));

        market.Sold("pelt", 5);
        Assert.Equal(7, market.Price("pelt", 10));
        market.Bought("pelt", 12);
        Assert.Equal(14, market.Price("pelt", 10));

        market.Sold("pelt", 100);
        Assert.Equal(4, market.Price("pelt", 10));
        market.Relax(40_000);
        Assert.Equal(10, market.Price("pelt", 10));
        Assert.Empty(market.Surplus);
    }

    [Fact]
    public void Guild_KeepsPostedQuests_InTheSave()
    {
        var guild = new Guild(Array.Empty<QuestDefinition>(), new[] { 20, 60 });
        QuestDefinition cull = Cull;
        Assert.True(guild.Post(cull));
        Assert.True(guild.Accept(cull.Id, new Inventory(), 0));
        Assert.False(guild.Withdraw(cull.Id));

        GuildSave save = SaveCodec.FromJson(SaveCodec.ToJson(new SaveGame { Guild = guild.Capture() }))!.Guild;
        var loaded = new Guild(Array.Empty<QuestDefinition>(), new[] { 20, 60 }, save: save);

        Assert.True(loaded.IsPosted(cull.Id));
        Assert.Single(loaded.ActiveQuests);
        Assert.Equal(cull, loaded.Quests.Single());
    }

    [Fact]
    public void NewCompanies_GetFreshNames()
    {
        var random = new SeededRandom(3);
        var taken = new List<string>();
        for (int i = 0; i < 10; i++)
        {
            taken.Add(AdventurerNames.Company(random, taken));
        }

        Assert.Equal(taken.Count, taken.Distinct().Count());
        Assert.EndsWith("le Rôdeur", AdventurerNames.Recruit(random, "le Rôdeur", taken));
    }
}
