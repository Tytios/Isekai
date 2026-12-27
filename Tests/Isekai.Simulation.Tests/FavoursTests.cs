using System.Collections.Generic;
using Isekai.Simulation.Town;
using Xunit;

namespace Isekai.Simulation.Tests;

public class FavoursTests
{
    private static Favours New(Dictionary<string, FavourSave>? save = null) => new(new[]
    {
        new FavourPlan("nest", "clarisse", new[]
        {
            new FavourStep(new Dictionary<string, int> { ["worm"] = 4 }),
            new FavourStep(new Dictionary<string, int>(), "wolf", 2),
        }),
    }, save);

    [Fact]
    public void Steps_follow_one_another_a_day_apart()
    {
        Favours favours = New();
        Assert.False(favours.IsReady("nest", _ => 9)); // Personne n'a encore rien demandé.
        favours.Hear("nest");
        Assert.False(favours.IsReady("nest", _ => 3));
        Assert.True(favours.IsReady("nest", _ => 4));
        Assert.Equal(4, favours.Finish("nest", 5)["worm"]);
        Assert.False(favours.IsOpen("nest", 5));
        Assert.True(favours.IsOpen("nest", 6));
    }

    [Fact]
    public void Hunts_count_once_heard_and_survive_a_save()
    {
        Favours favours = New(new() { ["nest"] = new FavourSave { Step = 1 } });
        Assert.Empty(favours.RecordKill("wolf"));
        favours.Hear("nest");
        Assert.Single(favours.RecordKill("wolf"));
        Favours again = New(favours.Capture());
        Assert.Equal(1, again.KillsLeft("nest"));
        again.RecordKill("wolf");
        Assert.True(again.IsReady("nest", _ => 0));
        again.Finish("nest", 3);
        Assert.True(again.IsOver("nest"));
        Assert.False(again.IsOpen("nest", 50));
        Assert.Empty(again.RecordKill("wolf"));
    }
}
