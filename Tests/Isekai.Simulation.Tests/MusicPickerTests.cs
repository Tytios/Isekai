using Isekai.Simulation.Feel;
using Xunit;

namespace Isekai.Simulation.Tests;

public class MusicPickerTests
{
    [Theory]
    [InlineData(12, false, MusicMood.Day)]
    [InlineData(12, true, MusicMood.Village)]
    [InlineData(19, false, MusicMood.Dusk)]
    [InlineData(6, false, MusicMood.Dusk)]
    [InlineData(23, true, MusicMood.Night)]
    [InlineData(2, false, MusicMood.Night)]
    public void TravellingMusicFollowsPlaceAndHour(double hour, bool village, MusicMood expected)
        => Assert.Equal(expected, MusicPicker.Travelling(hour, village));

    [Theory]
    [InlineData(3, 3, 1, false, MusicMood.Combat)]
    [InlineData(3, 6, 1, false, MusicMood.GrimCombat)]
    [InlineData(5, 2, 3, false, MusicMood.GrimCombat)]
    [InlineData(5, 2, 1, true, MusicMood.Boss)]
    public void FightMusicFollowsDanger(int hero, int foe, int count, bool boss, MusicMood expected)
        => Assert.Equal(expected, MusicPicker.Fighting(hero, foe, count, boss));
}
