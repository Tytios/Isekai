using Isekai.Simulation.Town;
using Isekai.Simulation.World;
using Xunit;

namespace Isekai.Simulation.Tests;

public class CoinsTests
{
    [Theory]
    [InlineData(0, "0\uE000", "0\uE000")]
    [InlineData(99, "99\uE000", "99\uE000")]
    [InlineData(100, "1\uE001", "1\uE001")]
    [InlineData(340, "3\uE001 40\uE000", "3\uE00140\uE000")]
    [InlineData(10_000, "1\uE002", "1\uE002")]
    [InlineData(10_000_000, "1\uE003", "1\uE003")]
    [InlineData(12_050_607, "1\uE003 205\uE002 6\uE001 7\uE000", "1\uE003205\uE0026\uE0017\uE000")]
    public void Copper_is_changed_into_the_fewest_coins(int copper, string text, string brief)
    {
        Assert.Equal(text, Coins.Text(copper));
        Assert.Equal(brief, Coins.Short(copper));
    }

    [Fact]
    public void A_platinum_coin_is_worth_a_thousand_gold()
        => Assert.Equal(1000 * 100 * 100, Coins.Platinum);

    [Fact]
    public void A_purse_never_overflows()
    {
        var purse = new Purse(Coins.Most - 1);
        purse.Earn(int.MaxValue);
        Assert.Equal(Coins.Most, purse.Copper);
    }

    [Fact]
    public void Bounties_grow_with_rank()
    {
        Assert.InRange(MonsterRanks.Bounty(1), 1, 3);
        Assert.InRange(MonsterRanks.Bounty(6), 5, 15);
        Assert.True(MonsterRanks.Bounty(16) > Coins.Silver);
        Assert.True(MonsterRanks.Bounty(32) > Coins.Gold);
        Assert.Equal(AdventurerRank.F, MonsterRanks.HunterFor(MonsterRank.E));
        Assert.Equal(AdventurerRank.S, MonsterRanks.HunterFor(MonsterRank.S));
    }

    [Fact]
    public void The_bestiary_learns_by_meeting_then_by_killing()
    {
        var book = new Bestiary();
        Assert.True(book.Meet("goblin"));
        Assert.False(book.Meet("goblin"));
        for (int i = 0; i < Bestiary.KillsToKnow; i++)
        {
            Assert.False(book.Knows("goblin"));
            book.RecordKill("goblin");
        }

        var again = new Bestiary(book.Capture());
        Assert.True(again.Knows("goblin"));
        Assert.False(again.Met("wolf"));
    }
}
