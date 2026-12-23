using System.Linq;
using Isekai.Simulation.World;
using Xunit;

namespace Isekai.Simulation.Tests;

public class PartyHelpTests
{
    private static HelpSituation At(float risk, int mood = 0, float health = 1f, float strength = 1f) => new(risk, mood, health, strength);

    [Fact]
    public void Nobody_bothers_for_a_safe_fight_or_when_wounded()
    {
        foreach (PartyTemper temper in System.Enum.GetValues<PartyTemper>())
        {
            Assert.Equal(0, PartyHelp.Chance(temper, At(0.4f, mood: 100)));
            Assert.Equal(0, PartyHelp.Chance(temper, At(2f, mood: 100, health: 0.3f)));
        }
    }

    [Fact]
    public void Generous_parties_come_more_when_danger_grows()
        => Assert.True(PartyHelp.Chance(PartyTemper.Generous, At(2f)) > PartyHelp.Chance(PartyTemper.Generous, At(1f)));

    [Fact]
    public void Opportunists_come_to_win_not_to_die()
    {
        Assert.True(PartyHelp.Chance(PartyTemper.Opportunist, At(1.2f)) >= 50);
        Assert.True(PartyHelp.Chance(PartyTemper.Opportunist, At(4f)) <= 10);
    }

    [Fact]
    public void Reserved_parties_only_help_people_they_like()
    {
        Assert.True(PartyHelp.Chance(PartyTemper.Reserved, At(2f)) <= 10);
        Assert.True(PartyHelp.Chance(PartyTemper.Reserved, At(2f, mood: 60)) >= 60);
    }

    [Fact]
    public void Mood_is_bounded_and_fades()
    {
        Assert.Equal(100, PartyHelp.Shift(90, 30));
        Assert.Equal(-100, PartyHelp.Shift(-90, -30));
        Assert.Equal(12, PartyHelp.Settle(20, 2));
        Assert.Equal(0, PartyHelp.Settle(-3, 5));
    }

    [Fact]
    public void Risk_compares_both_sides_and_loot_share_favours_the_hero()
    {
        Assert.Equal(1f, PartyHelp.Risk(new[] { (2, 20) }, new[] { (2, 20) }), 3);
        Assert.Equal(2f, PartyHelp.Risk(new[] { (1, 20) }, Enumerable.Repeat((1, 20), 2)), 3);
        Assert.Equal((0, 1, 1), (PartyHelp.LootShare(1), PartyHelp.LootShare(2), PartyHelp.LootShare(3)));
    }
}
