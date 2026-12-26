using System;
using System.Linq;
using System.Text.Json;
using Isekai.Simulation.Town;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>Histoires à étapes : les choix mènent quelque part, ferment des portes, et se retiennent.</summary>
public class StoryLogTests
{
    private static readonly StoryPlan Tale = new("tale", AdventurerRank.E, new[]
    {
        new StoryStepPlan("start", new[] { Choice("ask", "hunt"), Choice("doubt", "hunt") }),
        new StoryStepPlan("hunt", new[] { Choice("give", "end"), Choice("prove", "end", "doubt") }) { Prey = "wolf", PreyCount = 2 },
        new StoryStepPlan("end", new[] { Choice("tell", string.Empty), Choice("boast", string.Empty, "prove", "give") }),
    });

    private static StoryChoicePlan Choice(string id, string next, params string[] after) => new(id, next, after);

    [Fact]
    public void Rank_OpensTheStory_ButNeverClosesIt()
    {
        var log = new StoryLog();
        Assert.Null(log.StepOf(Tale, AdventurerRank.F));
        Assert.False(log.Choose(Tale, AdventurerRank.F, "ask"));
        Assert.True(log.Choose(Tale, AdventurerRank.E, "ask"));
        Assert.Equal("hunt", log.StepOf(Tale, AdventurerRank.F)?.Id);
    }

    [Fact]
    public void Prey_CountsOnlyDuringItsStep()
    {
        var log = new StoryLog();
        log.Slay(new[] { Tale }, "wolf");
        log.Choose(Tale, AdventurerRank.E, "ask");
        Assert.Equal(2, log.PreyLeft(Tale, AdventurerRank.E));
        Assert.Empty(log.Options(Tale, AdventurerRank.E));
        log.Slay(new[] { Tale }, "bear");
        log.Slay(new[] { Tale }, "wolf");
        Assert.False(log.Choose(Tale, AdventurerRank.E, "give"));
        log.Slay(new[] { Tale }, "wolf");
        Assert.True(log.Choose(Tale, AdventurerRank.E, "give"));
    }

    [Fact]
    public void EarlierChoices_OpenLaterOnes()
    {
        var log = new StoryLog();
        log.Choose(Tale, AdventurerRank.E, "ask");
        log.Slay(new[] { Tale }, "wolf");
        log.Slay(new[] { Tale }, "wolf");
        Assert.Equal(new[] { "give" }, log.Options(Tale, AdventurerRank.E).Select(c => c.Id));
        log.Choose(Tale, AdventurerRank.E, "give");
        Assert.Equal(2, log.Options(Tale, AdventurerRank.E).Count);
        log.Choose(Tale, AdventurerRank.E, "tell");
        Assert.True(log.IsOver("tale") && log.Chose("tale", "ask") && !log.Chose("tale", "doubt"));
        Assert.Null(log.StepOf(Tale, AdventurerRank.S));
    }

    [Fact]
    public void Save_KeepsStepPathAndPrey()
    {
        var log = new StoryLog();
        log.Choose(Tale, AdventurerRank.E, "doubt");
        log.Slay(new[] { Tale }, "wolf");
        string json = JsonSerializer.Serialize(log.Capture());
        var again = new StoryLog(JsonSerializer.Deserialize<System.Collections.Generic.Dictionary<string, StorySave>>(json));
        Assert.Equal(1, again.PreyLeft(Tale, AdventurerRank.E));
        Assert.True(again.Chose("tale", "doubt"));
    }

    [Fact]
    public void Problems_FindsDeadEndsAndLostSteps()
    {
        Assert.Empty(Tale.Problems());
        var broken = new StoryPlan("broken", AdventurerRank.F, new[]
        {
            new StoryStepPlan("a", new[] { Choice("x", "a") }),
            new StoryStepPlan("b", new[] { Choice("y", string.Empty, "z") }),
        });
        Assert.Equal(4, broken.Problems().Count());
        Assert.Contains(broken.Problems(), p => p.Contains("bloqué", StringComparison.Ordinal));
    }
}
