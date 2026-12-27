using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Town;
using Xunit;

namespace Isekai.Simulation.Tests;

public class VillageRevivalTests
{
    private static VillageWorks New(VillageWorksSave? save = null) => new(
        new[]
        {
            new WorkPlan("well", 0, new Dictionary<string, int> { ["stone"] = 3 }, 0, Prey: "spider", Kills: 2),
            new WorkPlan("barn", 0, new Dictionary<string, int> { ["wood"] = 2 }, 0),
            new WorkPlan("forge", 0, new Dictionary<string, int>(), 0, Prey: "spider", Kills: 1, NeedsDone: 2),
        }, save);

    [Fact]
    public void Kills_only_count_once_the_request_was_read()
    {
        VillageWorks works = New();
        Assert.Empty(works.RecordKill("spider", 1));
        works.Note("well");
        works.Note("forge");
        // La forge attend encore deux autres lieux : la chasse n'est comptée que pour le puits.
        Assert.Equal(new[] { "well" }, works.RecordKill("spider", 1));
        Assert.Empty(works.RecordKill("wolf", 1));
        Assert.Equal(1, works.KillsLeft("well"));
    }

    [Fact]
    public void A_place_rises_at_once_when_everything_is_there()
    {
        VillageWorks works = New();
        works.Note("well");
        works.GiveMaterial("well", "stone", 3, 1);
        Assert.False(works.Finish("well", 1));
        works.RecordKill("spider", 1);
        works.RecordKill("spider", 1);
        // La dernière bête ne suffit pas : on s'y met quand le héros revient.
        Assert.Equal(WorkStage.Open, works.StageOf("well", 1));
        Assert.True(works.Finish("well", 1));
        Assert.Equal(WorkStage.Done, works.StageOf("well", 1));
        works.GiveMaterial("barn", "wood", 2, 1);
        Assert.Equal(WorkStage.Done, works.StageOf("barn", 1));
    }

    [Fact]
    public void Some_places_wait_for_others()
    {
        VillageWorks works = New(new VillageWorksSave { Works = new() { ["barn"] = new WorkSave { StartedDay = 0 } } });
        Assert.Equal(WorkStage.Waiting, works.StageOf("forge", 5));
        works = New(new VillageWorksSave { Works = new() { ["barn"] = new WorkSave { StartedDay = 0 }, ["well"] = new WorkSave { StartedDay = 0 } } });
        Assert.Equal(WorkStage.Open, works.StageOf("forge", 5));
    }

    [Fact]
    public void Life_returns_by_stages_and_never_leaves()
    {
        Assert.Equal(new[] { VillageLife.Silent, VillageLife.Embers, VillageLife.Embers, VillageLife.Hamlet, VillageLife.Hamlet, VillageLife.Hamlet, VillageLife.Village, VillageLife.Village, VillageLife.Village, VillageLife.Town },
            Enumerable.Range(0, 10).Select(n => VillageRevival.LifeOf(n, 9)));
        VillageWorks works = New();
        works.GiveMaterial("barn", "wood", 2, 1);
        Assert.Equal(VillageRevival.LifeOf(works, 1), VillageRevival.LifeOf(New(works.Capture()), 500));
    }

    [Fact]
    public void Every_prey_has_its_lair_near_the_village()
    {
        var village = new HexCoord(18, 6);
        string[] preys = { "wolf", "goblin", "wolf", "golem" };
        IReadOnlyDictionary<string, HexCoord> lairs = VillageRevival.LairsAround(village, preys, c => c.Q % 2 == 0, 7);
        Assert.Equal(3, lairs.Count);
        Assert.Equal(3, lairs.Values.Distinct().Count());
        Assert.All(lairs.Values, c => Assert.InRange(c.DistanceTo(village), VillageRevival.NearestLair, VillageRevival.FarthestLair));
        Assert.All(lairs.Values, c => Assert.Equal(0, c.Q % 2));
        Assert.Equal(lairs, VillageRevival.LairsAround(village, preys, c => c.Q % 2 == 0, 7));
    }
}
