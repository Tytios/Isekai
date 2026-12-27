using System.Linq;
using Isekai.Simulation.Town;
using Isekai.Simulation.World;
using Xunit;

namespace Isekai.Simulation.Tests;

public class FestivalTests
{
    [Fact]
    public void Each_season_has_exactly_one_festival()
    {
        var days = Enumerable.Range(0, 28).Where(d => FestivalClock.IsFeastDay(d)).ToList();
        Assert.Equal(4, days.Count);
        Assert.Equal(4, days.Select(WeatherClock.SeasonOf).Distinct().Count());
        Assert.All(Enumerable.Range(0, 28), d => Assert.True(FestivalClock.IsFeastDay(d + FestivalClock.DaysUntil(d))));
        // Un autre village fête un autre jour : on peut faire les deux.
        Assert.All(Enumerable.Range(0, 28), d => Assert.True(FestivalClock.IsFeastDay(d + FestivalClock.DaysUntil(d, 5), 5) && !FestivalClock.IsFeastDay(d + FestivalClock.DaysUntil(d, 5))));
    }

    [Fact]
    public void People_gather_but_shops_close_late_and_the_gate_is_kept()
    {
        var well = new ScheduleEntry(8, "puise", "well");
        Assert.Equal(FestivalClock.Place, FestivalClock.During(well, 11, works: false)!.Place);
        Assert.Equal("well", FestivalClock.During(well, 9, works: false)!.Place);
        Assert.Equal("well", FestivalClock.During(well, 11, works: true)!.Place);
        Assert.Equal(FestivalClock.Place, FestivalClock.During(well, 18, works: true)!.Place);
        // Celui qui rentrait souper ressort : c'est la fête.
        Assert.Equal(FestivalClock.Place, FestivalClock.During(new ScheduleEntry(18, "soupe", Routine.Home), 19, works: false)!.Place);
        Assert.Equal("gate", FestivalClock.During(new ScheduleEntry(8, "garde", "gate"), 18, works: false)!.Place);
        Assert.Equal(Routine.Bed, FestivalClock.During(new ScheduleEntry(8, "dort", Routine.Bed), 18, works: false)!.Place);
        Assert.Equal("feast_stage", FestivalClock.During(new ScheduleEntry(8, "joue", "feast_stage"), 18, works: false)!.Place);
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(1, 1)]
    [InlineData(2, 3)]
    [InlineData(3, 2)]
    public void A_patient_player_can_always_hit_the_centre(int across, int down)
    {
        var game = new FairGame(new FairRules(1.5, across, down), seed: 3, day: 10, attempt: 0);
        while (!game.IsOver)
        {
            double best = Enumerable.Range(0, 800).Select(i => i / 100.0).MinBy(t => game.Aim(t).Length());
            Assert.Equal(10, game.Throw(best));
        }

        Assert.Equal(50, game.Total);
        Assert.Equal(0, game.Throw(0));
    }

    [Fact]
    public void Points_fall_with_distance_and_the_score_to_beat_is_fixed_for_the_day()
    {
        Assert.Equal(10, FairGame.PointsAt(new(0.05f, 0f)));
        Assert.Equal(4, FairGame.PointsAt(new(0.4f, 0f)));
        Assert.Equal(1, FairGame.PointsAt(new(0.9f, 0.3f)));
        Assert.Equal(0, FairGame.PointsAt(new(1f, 0.2f)));
        Assert.Equal(FairGame.ScoreToBeat(7, 3), FairGame.ScoreToBeat(7, 3));
        Assert.InRange(FairGame.ScoreToBeat(7, 3), 20, 45);
    }
}
