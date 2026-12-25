using System.Collections.Generic;
using Isekai.Simulation.Common;
using Isekai.Simulation.Town;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>Habitants du village : heure, emploi du temps, dialogues.</summary>
public class VillagerTests
{
    [Fact]
    public void Clock_StartsInTheMorning_AndLoopsEveryDay()
    {
        Assert.Equal(8, DayClock.Hour(0), 3);
        Assert.Equal(20, DayClock.Hour(DayClock.DayLengthSeconds / 2), 3);
        Assert.Equal(8, DayClock.Hour(DayClock.DayLengthSeconds), 3);
        Assert.True(DayClock.IsNight(23));
        Assert.False(DayClock.IsNight(12));
        Assert.Equal("14 h 30", DayClock.Format(14.5));
    }

    [Fact]
    public void Routine_FollowsTheSchedule_AndNightContinuesYesterday()
    {
        var schedule = new[]
        {
            new ScheduleEntry(7, "ouvre l'étal", "market"),
            new ScheduleEntry(19, "boit une chope", "tavern"),
            new ScheduleEntry(22, "dort", "home"),
        };

        Assert.Equal("market", Routine.Current(schedule, 12)?.Place);
        Assert.Equal("tavern", Routine.Current(schedule, 20.5)?.Place);
        Assert.Equal("home", Routine.Current(schedule, 3)?.Place);
        Assert.Null(Routine.Current(new ScheduleEntry[0], 3));
    }

    [Fact]
    public void Dialogue_AtHome_PrefersHomeLines_EvenAtNight()
    {
        var lines = new[] { new DialogueLine("partout"), new DialogueLine("de nuit", Night: true), new DialogueLine("chez soi", Place: Routine.Home) };
        for (int seed = 0; seed < 20; seed++)
        {
            Assert.Equal("chez soi", Dialogue.Pick(lines, new DialogueContext(0, Routine.Home, new HashSet<string>(), IsNight: true), new SeededRandom(seed))!.Text);
            Assert.Equal("de nuit", Dialogue.Pick(lines, new DialogueContext(0, "square", new HashSet<string>(), IsNight: true), new SeededRandom(seed))!.Text);
        }
    }

    [Fact]
    public void House_IsOpen_UnlessSomeoneSleeps_AndAlwaysToItsOwnHero()
    {
        Assert.True(Routine.IsHome("home") && Routine.IsHome("bed") && !Routine.IsHome("tavern") && !Routine.IsHome(null));
        Assert.True(Routine.MayEnter(new[] { "market", null }, ownHouse: false));
        Assert.True(Routine.MayEnter(new[] { "home", "tavern" }, ownHouse: false));
        Assert.False(Routine.MayEnter(new[] { "home", "bed" }, ownHouse: false));
        Assert.True(Routine.MayEnter(new[] { "bed", "bed" }, ownHouse: true));
    }

    [Theory]
    [InlineData(19.9, false)]
    [InlineData(20, true)]
    [InlineData(23.5, true)]
    [InlineData(4.9, true)]
    [InlineData(5, false)]
    [InlineData(12, false)]
    public void FamilyBed_IsForTheNight(double hour, bool ready) => Assert.Equal(ready, FamilyHome.BedIsReady(hour));

    [Theory]
    [InlineData(1, 36, 18)]
    [InlineData(18, 36, 18)]
    [InlineData(30, 36, 30)]
    [InlineData(1, 35, 18)]
    public void Soup_NeverGivesMoreThanHalf(int hp, int max, int after) => Assert.Equal(after, FamilyHome.Soup(hp, max));

    [Fact]
    public void Dialogue_PrefersQuestLines_ThenPlaceLines_AndRespectsRank()
    {
        var lines = new[]
        {
            new DialogueLine("Bonjour."),
            new DialogueLine("Belle marchandise, hein ?", Place: "market"),
            new DialogueLine("Les loups, toujours les loups…", QuestId: "hunt_wolves"),
            new DialogueLine("Un rang C ! Quel honneur.", MinRank: 3),
        };
        var random = new SeededRandom(1);
        var none = new HashSet<string>();

        Assert.Equal("Bonjour.", Dialogue.Pick(lines, new DialogueContext(0, "square", none, false), random)?.Text);
        Assert.Equal("Belle marchandise, hein ?", Dialogue.Pick(lines, new DialogueContext(0, "market", none, false), random)?.Text);
        Assert.Equal("Les loups, toujours les loups…", Dialogue.Pick(lines, new DialogueContext(0, "market", new HashSet<string> { "hunt_wolves" }, false), random)?.Text);
        Assert.Null(Dialogue.Pick(new[] { new DialogueLine("Bonsoir.", Night: true) }, new DialogueContext(0, "square", none, false), random));
    }
}
