using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Town;
using Xunit;

namespace Isekai.Simulation.Tests;

public class ClauseTests
{
    private static readonly ClauseDefinition Clean = new("untouched", ClauseKind.Untouched, 0, 1f);
    private static readonly ClauseDefinition Swift = new("swift", ClauseKind.Swift, 3, 0.5f);

    private static QuestDefinition Hunt(string id, QuestKind kind = QuestKind.Hunt) => new(id, "t", "d", kind, "wolf", 2, AdventurerRank.F, 10, 10, 10, 0);

    [Fact]
    public void About_half_the_hunts_carry_one_and_it_never_changes_within_the_day()
    {
        ClauseDefinition[] all = { Clean, Swift };
        List<ClauseDefinition?> offers = Enumerable.Range(0, 400).Select(i => ClauseBook.Offer(Hunt($"q{i % 20}"), i / 20, all)).ToList();

        Assert.InRange(offers.Count(o => o is not null), 140, 260);
        Assert.Contains(Clean, offers);
        Assert.Contains(Swift, offers);
        Assert.Equal(offers, Enumerable.Range(0, 400).Select(i => ClauseBook.Offer(Hunt($"q{i % 20}"), i / 20, all)));
        Assert.All(Enumerable.Range(0, 30), d => Assert.Null(ClauseBook.Offer(Hunt("q", QuestKind.Gather), d, all)));
    }

    [Fact]
    public void It_can_be_tried_again_and_once_kept_it_stays_kept()
    {
        var book = new ClauseBook();
        book.Take("q", Clean);

        Assert.False(book.Judge("q", Clean, new FightFacts { HitsTaken = 2 }));
        Assert.True(book.Judge("q", Clean, new FightFacts()));
        Assert.False(book.Judge("q", Clean, new FightFacts()));
        Assert.True(new ClauseBook(book.Capture()).Of("q")!.Kept);
        Assert.False(book.Judge("other", Clean, new FightFacts()));
    }

    [Theory]
    [InlineData(3, true)]
    [InlineData(4, false)]
    public void Rounds_are_counted_to_the_last(int rounds, bool kept) => Assert.Equal(kept, Swift.Holds(new FightFacts { Rounds = rounds }));

    [Fact]
    public void The_bonus_is_a_share_of_the_reward_and_never_nothing()
    {
        Assert.Equal(20, Swift.BonusOn(40));
        Assert.Equal(1, Swift.BonusOn(1));
    }
}
