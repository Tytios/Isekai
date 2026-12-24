using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Common;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Town;
using Isekai.Simulation.World;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>Rumeurs, Treize, réputation, repas et mémoire du monde.</summary>
public class TavernLifeTests
{
    private static readonly Rumor Ruin = new(RumorKind.Ruin, "3,4", "Des pierres.", 3, 4);
    private static readonly Rumor Wolf = new(RumorKind.Monster, "lair", "Un loup.", 5, 5);

    [Fact]
    public void Rumors_AreHeardOnce_ThenThereIsNothingToSell()
    {
        var book = new RumorBook();
        var random = new SeededRandom(1);
        Rumor[] facts = { Ruin, Wolf };
        var heard = new HashSet<string> { book.Hear(facts, 2, random)!.Subject, book.Hear(facts, 2, random)!.Subject };
        Assert.Equal(2, heard.Count);
        Assert.False(book.HasMore(facts));
        Assert.Null(book.Hear(facts, 2, random));
        Assert.True(book.Knows(RumorKind.Ruin, Ruin.Cell!.Value));
        Assert.All(book.Known, r => Assert.Equal(2, r.Day));
    }

    [Fact]
    public void News_IsToldAtTheTavern_AndOldNewsIsForgotten()
    {
        var book = new RumorBook();
        for (int i = 0; i < 20; i++)
        {
            book.Spread($"nouvelle {i}");
        }

        Assert.InRange(book.News.Count, 1, 10);
        Assert.Equal("nouvelle 19", book.Hear(Array.Empty<Rumor>(), 1, new SeededRandom(1))!.Text);
        Assert.DoesNotContain("nouvelle 19", book.News);
        // Un ragot ne marque rien sur la carte.
        Assert.Empty(book.Known);
    }

    [Fact]
    public void Rumors_GoStale_AndDisappearWhenOver()
    {
        var book = new RumorBook(new[] { Ruin with { Day = 1 }, Wolf with { Day = 1 } });
        book.Prune(2, _ => false);
        Assert.Equal(2, book.Known.Count);
        book.Prune(10, _ => false);
        Assert.Equal(RumorKind.Ruin, Assert.Single(book.Known).Kind);
        book.Prune(10, r => r.Kind == RumorKind.Ruin);
        Assert.Empty(book.Known);
    }

    [Fact]
    public void Thirteen_PlaysByItsRules()
    {
        for (int seed = 0; seed < 300; seed++)
        {
            var game = new ThirteenGame(new SeededRandom(seed));
            while (game.Outcome == ThirteenOutcome.Playing && game.HeroTotal < 11)
            {
                game.Throw();
            }

            game.Stop();
            Assert.NotEqual(ThirteenOutcome.Playing, game.Outcome);
            if (game.HeroTotal > ThirteenGame.Goal)
            {
                Assert.Equal(ThirteenOutcome.Lost, game.Outcome);
                Assert.Empty(game.Rival);
            }
            else
            {
                Assert.True(game.RivalTotal >= ThirteenGame.RivalStops);
                bool better = game.RivalTotal > ThirteenGame.Goal || game.HeroTotal > game.RivalTotal;
                Assert.Equal(better ? ThirteenOutcome.Won : game.HeroTotal == game.RivalTotal ? ThirteenOutcome.Even : ThirteenOutcome.Lost, game.Outcome);
            }

            Assert.Equal(game.Outcome == ThirteenOutcome.Won ? 5 : game.Outcome == ThirteenOutcome.Lost ? -5 : 0, game.Payout(5));
        }
    }

    [Fact]
    public void Thirteen_IsNeitherAGoldMineNorAScam()
    {
        // Au meilleur seuil d'arrêt, on gagne à peine ; à un mauvais, on perd sans se ruiner.
        double Gain(int stopAt)
        {
            int won = 0;
            for (int seed = 0; seed < 8000; seed++)
            {
                var game = new ThirteenGame(new SeededRandom(seed * 7919));
                while (game.Outcome == ThirteenOutcome.Playing && game.HeroTotal < stopAt)
                {
                    game.Throw();
                }

                game.Stop();
                won += game.Payout(1);
            }

            return won / 8000.0;
        }

        Assert.InRange(Enumerable.Range(6, 8).Max(Gain), -0.10, 0.12);
        Assert.True(Gain(13) < 0);
    }

    [Fact]
    public void Standing_StaysInBounds_AndChangesPrices()
    {
        Assert.Equal(Standing.Most, Standing.Shift(Standing.Most, 3));
        Assert.Equal(-Standing.Most, Standing.Shift(-Standing.Most, -3));
        Assert.True(Standing.Price(100, 3) < 100);
        Assert.True(Standing.Price(100, -3) > 100);
        Assert.Equal(1, Standing.Price(1, Standing.Most));
        Assert.Equal(0, Standing.Price(0, -2));
        Assert.Equal(5, Enumerable.Range(-Standing.Most, (Standing.Most * 2) + 1).Select(Standing.Describe).Distinct().Count());
    }

    [Fact]
    public void Meal_LastsOneDay()
    {
        MealSave meal = MealSave.Eat("soup", 100);
        Assert.True(meal.Lasts(100 + DayClock.DayLengthSeconds - 1));
        Assert.False(meal.Lasts(100 + DayClock.DayLengthSeconds));
    }

    [Fact]
    public void BrawlWinner_IsTheOneWhoLandedMore()
    {
        BrawlBeat Hit(int who, bool blocked = false) => new(1, who, BrawlMove.Punch, blocked);
        Assert.Equal(TavernBrawl.Clumsy, TavernBrawl.Winner(new[] { Hit(TavernBrawl.Clumsy), Hit(TavernBrawl.Clumsy), Hit(TavernBrawl.Bumped) }));
        Assert.Equal(TavernBrawl.Bumped, TavernBrawl.Winner(new[] { Hit(TavernBrawl.Clumsy, blocked: true), Hit(TavernBrawl.Bumped) }));
        Assert.Equal(-1, TavernBrawl.Winner(Array.Empty<BrawlBeat>()));
    }

    [Fact]
    public void Chronicle_EachVillagerCommentsOnce_TheMostStrikingDeedFirst()
    {
        var chronicle = new Chronicle();
        Assert.Null(chronicle.Mention("marthe", 1));
        chronicle.Record(DeedKind.SlewAlpha, "Loup alpha", 1);
        chronicle.Record(DeedKind.QuestDone, "Du bois", 1);

        Assert.Equal("Loup alpha", chronicle.Mention("marthe", 2)!.Subject);
        Assert.Null(chronicle.Mention("marthe", 2));
        Assert.Equal("Loup alpha", chronicle.Mention("odric", 2)!.Subject);

        chronicle.Record(DeedKind.Fell, "Ours", 2);
        Assert.Equal(DeedKind.Fell, chronicle.Mention("marthe", 2)!.Kind);
        // Plus personne n'en parle après quelques jours ; la chanson, elle, reste.
        Assert.Null(chronicle.Mention("elwen", 2 + Chronicle.FreshDays + 1));
        Assert.Equal("Loup alpha", chronicle.Ballad!.Subject);
    }

    [Fact]
    public void Chronicle_SurvivesASave_AndDoesNotGrowForever()
    {
        var chronicle = new Chronicle();
        for (int i = 0; i < 100; i++)
        {
            chronicle.Record(DeedKind.QuestDone, $"quête {i}", i / 10);
        }

        Assert.True(chronicle.Deeds.Count < 40);
        chronicle.Mention("marthe", 9);
        var back = new Chronicle(chronicle.Capture());
        Assert.Equal(chronicle.Deeds, back.Deeds);
        Assert.Null(back.Mention("marthe", 9));
        Assert.NotNull(back.Mention("odric", 9));
        Assert.Equal("hier", Chronicle.When(new Deed(1, DeedKind.Fell, "x", 4), 5));
    }

    [Fact]
    public void LocalPrices_MakeTradingBetweenVillagesWorthIt()
    {
        var mine = new Market(null, new Dictionary<string, double> { ["iron_ore"] = 0.6, ["bread"] = 1.5 });
        Assert.Equal(6, mine.Price("iron_ore", 10));
        Assert.Equal(15, mine.Price("bread", 10));
        Assert.Equal(1.0, mine.Scarcity("iron_ore"));
        mine.Sold("bread", 5);
        Assert.True(mine.Price("bread", 10) < 15);
    }
}
