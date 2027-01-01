using Isekai.Simulation.Town;
using Xunit;

namespace Isekai.Simulation.Tests;

public class WatcherTests
{
    private const double Hired = 500, Over = Hired + (Watcher.Days * DayClock.DayLengthSeconds);

    [Fact]
    public void NobodyWatches_BeforeHeIsHired()
    {
        var watcher = new Watcher();
        Assert.False(watcher.IsWatching(0));
        Assert.False(watcher.HasLeft(1e9));
    }

    [Fact]
    public void HeWatchesThreeDays_AndNotAnHourMore()
    {
        var watcher = new Watcher();
        watcher.Hire(Hired);
        Assert.True(watcher.IsWatching(Hired) && watcher.IsWatching(Over - 1));
        Assert.False(watcher.IsWatching(Over));
        Assert.False(watcher.HasLeft(Over - 1));
    }

    [Fact]
    public void HisLeavingIsNewsOnce_EvenAfterASave()
    {
        var watcher = new Watcher();
        watcher.Hire(Hired);
        var back = new Watcher(watcher.EndsAt);
        Assert.True(back.HasLeft(Over));
        back.Settle();
        Assert.False(back.HasLeft(Over + 1));
        Assert.False(new Watcher(back.EndsAt).HasLeft(Over + 1));
    }

    [Fact]
    public void HeAsksForNothing_ButOneStillAches()
        => Assert.True(DeathReturn.Watched is { Place: ReturnPlace.Ranger, GoldCost: 0, HpRatio: < 0.5f, StaminaRatio: < 0.5f });
}
