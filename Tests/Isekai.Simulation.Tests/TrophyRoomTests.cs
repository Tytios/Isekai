using System.Linq;
using Isekai.Simulation.Progression;
using Xunit;

namespace Isekai.Simulation.Tests;

public class TrophyRoomTests
{
    [Fact]
    public void OnlyTheBestHeadOfEachSpecies_IsKept()
    {
        var room = new TrophyRoom();
        Assert.True(room.Hang(new Trophy("wolf", "Loup", 6, 2)));
        Assert.False(room.Hang(new Trophy("wolf", "Autre loup", 6, 3)));
        Assert.True(room.Hang(new Trophy("bear", "Ours", 9, 4)));
        Assert.True(room.Hang(new Trophy("wolf", "Loup le Borgne", 11, 5)));
        Assert.Equal(new[] { "Loup le Borgne", "Ours" }, room.Heads.Select(h => h.Name));
    }

    [Fact]
    public void AMemento_IsKeptOnce_AndSurvivesTheSave()
    {
        var room = new TrophyRoom();
        Assert.True(room.Keep(new Trophy("mill", "Moulin", 3, 8)));
        Assert.False(room.Keep(new Trophy("mill", "Moulin", 5, 20)));
        var again = new TrophyRoom(room.Capture());
        Assert.Equal(8, Assert.Single(again.Mementos).Day);
        Assert.Empty(new TrophyRoom(null).Heads);
    }
}
