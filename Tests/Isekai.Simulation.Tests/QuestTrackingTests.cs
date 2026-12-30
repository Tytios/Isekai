using Isekai.Simulation.Saves;
using Isekai.Simulation.Town;
using Xunit;

namespace Isekai.Simulation.Tests;

public class QuestTrackingTests
{
    [Fact]
    public void One_quest_is_followed_and_another_takes_its_place()
    {
        var tracking = new QuestTracking();
        tracking.Refresh(new[] { "a", "b" });
        tracking.Refresh(new[] { "a", "b", "c", "d" });
        Assert.Equal(new[] { "a" }, tracking.Followed);
        tracking.Toggle("d");
        Assert.Equal(new[] { "d" }, tracking.Followed);
        tracking.Toggle("d");
        Assert.Empty(tracking.Followed);
    }

    [Fact]
    public void A_quest_put_aside_does_not_come_back_by_itself()
    {
        var tracking = new QuestTracking();
        tracking.Refresh(new[] { "a", "b" });
        tracking.Toggle("a");
        var save = new SaveGame { Guild = new GuildSave { Tracking = tracking.Capture() } };
        tracking = new QuestTracking(SaveCodec.FromJson(SaveCodec.ToJson(save))!.Guild.Tracking);
        tracking.Refresh(new[] { "a", "b" });
        Assert.Empty(tracking.Followed);
    }

    [Fact]
    public void A_finished_quest_leaves_and_is_new_again_if_taken_again()
    {
        var tracking = new QuestTracking();
        tracking.Refresh(new[] { "a" });
        tracking.Toggle("a");
        tracking.Refresh(System.Array.Empty<string>());
        tracking.Refresh(new[] { "a" });
        Assert.True(tracking.Follows("a"));
    }
}
