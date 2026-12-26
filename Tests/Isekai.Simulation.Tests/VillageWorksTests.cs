using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Town;
using Xunit;

namespace Isekai.Simulation.Tests;

public class VillageWorksTests
{
    private static VillageWorks New(VillageWorksSave? save = null) => new(
        new[]
        {
            new WorkPlan("dyke", 100, new Dictionary<string, int> { ["wood"] = 4 }, 2),
            new WorkPlan("house", 200, new Dictionary<string, int>(), 3, "dyke"),
        }, save);

    [Fact]
    public void Gifts_never_take_more_than_needed_and_start_the_work()
    {
        VillageWorks works = New();
        Assert.Equal(60, works.GiveCopper("dyke", 60, 5));
        Assert.Equal(40, works.GiveCopper("dyke", 500, 5));
        Assert.Equal(WorkStage.Open, works.StageOf("dyke", 5));
        Assert.Equal(4, works.GiveMaterial("dyke", "wood", 9, 5));
        Assert.Equal(WorkStage.Building, works.StageOf("dyke", 5));
        Assert.Equal(1, works.DaysLeft("dyke", 6));
        Assert.Equal(WorkStage.Done, works.StageOf("dyke", 7));
        Assert.Equal(0, works.GiveCopper("dyke", 10, 7));
    }

    [Fact]
    public void Quests_alone_build_anything()
    {
        VillageWorks works = New();
        for (int i = 0; i < 7; i++)
        {
            Assert.Equal("dyke", works.Help(1));
        }

        Assert.Equal(WorkStage.Building, works.StageOf("dyke", 1));
        // L'autre attend encore : personne à aider.
        Assert.Null(works.Help(1));
        Assert.Equal("house", works.Help(3));
    }

    [Fact]
    public void Help_goes_where_the_hero_gave()
    {
        var works = new VillageWorks(new[] { new WorkPlan("a", 50, new Dictionary<string, int>(), 1), new WorkPlan("b", 50, new Dictionary<string, int>(), 1) });
        works.GiveCopper("b", 5, 0);
        Assert.Equal("b", works.Help(0));
        Assert.Equal(50, works.CopperLeft("a"));
        Assert.Equal(38, works.CopperLeft("b"));
    }

    [Fact]
    public void A_work_waits_for_the_one_before()
    {
        VillageWorks works = New();
        Assert.Equal(WorkStage.Waiting, works.StageOf("house", 0));
        Assert.Equal(0, works.GiveCopper("house", 50, 0));
    }

    [Fact]
    public void The_news_is_told_once_and_survives_the_save()
    {
        VillageWorks works = New();
        works.GiveCopper("dyke", 100, 0);
        works.GiveMaterial("dyke", "wood", 4, 0);
        Assert.Empty(works.TakeFinished(1));
        works = New(works.Capture());
        Assert.Equal("dyke", works.Favourite);
        Assert.Equal(new[] { "dyke" }, works.TakeFinished(2));
        Assert.Empty(New(works.Capture()).TakeFinished(9));
        Assert.True(works.TakeDaily("dyke", 3));
        Assert.False(New(works.Capture()).TakeDaily("dyke", 3));
        Assert.True(works.TakeDaily("dyke", 4));
        Assert.False(works.TakeDaily("house", 4));
    }
}
