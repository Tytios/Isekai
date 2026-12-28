using Isekai.Simulation.Saves;
using Isekai.Simulation.Town;
using Xunit;

namespace Isekai.Simulation.Tests;

public class QuestTrackingTests
{
    [Fact]
    public void New_quests_are_followed_while_there_is_room()
    {
        var tracking = new QuestTracking();
        tracking.Refresh(new[] { "a", "b" });
        tracking.Refresh(new[] { "a", "b", "c", "d" });
        Assert.Equal(new[] { "a", "b", "c" }, tracking.Followed);
        Assert.False(tracking.Toggle("d"));
        Assert.True(tracking.Toggle("a"));
        Assert.True(tracking.Toggle("d"));
        Assert.Equal(new[] { "b", "c", "d" }, tracking.Followed);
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
        Assert.Equal(new[] { "b" }, tracking.Followed);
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
