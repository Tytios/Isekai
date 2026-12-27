using Isekai.Simulation.Feel;
using Xunit;

namespace Isekai.Simulation.Tests;

public class MusicPickerTests
{
    [Theory]
    [InlineData(12, MusicPlace.Wild, false, MusicMood.Day)]
    [InlineData(12, MusicPlace.Village, false, MusicMood.Village)]
    [InlineData(19, MusicPlace.Wild, false, MusicMood.Dusk)]
    [InlineData(6, MusicPlace.Wild, false, MusicMood.Dusk)]
    [InlineData(23, MusicPlace.Village, false, MusicMood.Night)]
    [InlineData(2, MusicPlace.Wild, true, MusicMood.Night)]
    [InlineData(12, MusicPlace.Wild, true, MusicMood.Snow)]
    [InlineData(12, MusicPlace.Village, true, MusicMood.Village)]
    [InlineData(19, MusicPlace.Capital, true, MusicMood.Capital)]
    [InlineData(23, MusicPlace.Capital, false, MusicMood.Night)]
    [InlineData(2, MusicPlace.Dungeon, false, MusicMood.Dungeon)]
    [InlineData(12, MusicPlace.Deep, true, MusicMood.Deep)]
    public void TravellingMusicFollowsPlaceAndHour(double hour, MusicPlace place, bool snowing, MusicMood expected)
        => Assert.Equal(expected, MusicPicker.Travelling(hour, place, snowing));

    [Theory]
    [InlineData(3, 3, 1, false, MusicMood.Combat)]
    [InlineData(3, 6, 1, false, MusicMood.GrimCombat)]
    [InlineData(5, 2, 3, false, MusicMood.GrimCombat)]
    [InlineData(5, 2, 1, true, MusicMood.Boss)]
    public void FightMusicFollowsDanger(int hero, int foe, int count, bool boss, MusicMood expected)
        => Assert.Equal(expected, MusicPicker.Fighting(hero, foe, count, boss));
}
