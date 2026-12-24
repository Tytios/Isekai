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

/// <summary>Directeur du monde : population, marché, quêtes dynamiques, nouveaux groupes.</summary>
public class WorldDirectorTests
{
    private static readonly SpeciesCensus Crowded = new("wolf", "Loups", 9, 3, 2);
    private static readonly SpeciesCensus Balanced = new("slime", "Slimes", 4, 3, 1);

    [Fact]
    public void Overpopulation_PostsACullQuest_ThatGrowsWithTheExcess()
    {
        QuestDefinition quest = WorldDirector.CullQuest(Crowded)!;
        Assert.Equal("cull_wolf", quest.Id);
        Assert.Equal(QuestKind.Hunt, quest.Kind);
        Assert.Equal(6, quest.Count);
        Assert.Null(WorldDirector.CullQuest(Balanced));
        Assert.True(quest.RewardGold > WorldDirector.CullQuest(Crowded with { Population = 6 })!.RewardGold);
    }

    [Fact]
    public void Packs_Breed_UntilTheyAreFull()
    {
        Assert.True(WorldDirector.ShouldBreed(Balanced));
        Assert.False(WorldDirector.ShouldBreed(Crowded));
        Assert.False(WorldDirector.ShouldBreed(Balanced with { Lairs = 0 }));
    }

    [Fact]
    public void Review_PostsAndWithdraws_WithoutTouchingAcceptedQuests()
    {
        QuestDefinition oldSlimeCull = WorldDirector.CullQuest(Balanced with { Population = 9 })!;
        var shortage = new GoodsCensus("wolf_pelt", "Peau de loup", 5, 1.6);

        DirectorReview review = WorldDirector.Review(new[] { Crowded, Balanced }, new[] { shortage }, new[] { oldSlimeCull }, new HashSet<string>());
        // Deux besoins, mais une seule annonce rouge à la fois au tableau : une urgence de plus n'est plus une urgence.
        Assert.Single(review.Post);
        Assert.Contains(review.Post[0].Id, new[] { "cull_wolf", "need_wolf_pelt" });
        Assert.Equal(new[] { "cull_slime" }, review.Withdraw);

        review = WorldDirector.Review(new[] { Balanced }, Array.Empty<GoodsCensus>(), new[] { oldSlimeCull }, new HashSet<string> { "cull_slime" });
        Assert.Empty(review.Withdraw);
    }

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
        market.Relax(10_000);
        Assert.Equal(10, market.Price("pelt", 10));
        Assert.Empty(market.Surplus);
    }

    [Fact]
    public void Guild_KeepsPostedQuests_InTheSave()
    {
        var guild = new Guild(Array.Empty<QuestDefinition>(), new[] { 20, 60 });
        QuestDefinition cull = WorldDirector.CullQuest(Crowded)!;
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
