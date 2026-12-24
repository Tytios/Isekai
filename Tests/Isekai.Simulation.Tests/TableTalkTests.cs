using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Common;
using Isekai.Simulation.Town;
using Xunit;

namespace Isekai.Simulation.Tests;

public sealed class TableTalkTests
{
    private static readonly TalkGuest[] Four = { new(0, HasMug: true), new(1, HasMug: true, HasFood: true), new(2), new(3, HasMug: true) };

    private static IEnumerable<TalkScene> Evening(IReadOnlyList<TalkGuest> guests, bool music = true, bool somber = false, int seed = 5, int count = 200)
    {
        var talk = new TableTalk(new SeededRandom(seed));
        return Enumerable.Range(0, count).Select(_ => talk.Next(guests, music, somber)).ToList();
    }

    [Fact]
    public void AnEveningMixesEveryKindOfMoment()
        => Assert.Equal(7, Evening(Four).Select(s => s.Kind).Distinct().Count());

    [Fact]
    public void ATableNeverRepeatsItselfTwiceInARow()
    {
        List<TalkKind> kinds = Evening(Four).Select(s => s.Kind).ToList();
        Assert.All(kinds.Zip(kinds.Skip(1)), pair => Assert.NotEqual(pair.First, pair.Second));
    }

    [Fact]
    public void EveryBeatFitsInItsSceneAndInvolvesSomeoneSeated()
    {
        foreach (TalkScene scene in Evening(Four))
        {
            Assert.NotEmpty(scene.Beats);
            Assert.All(scene.Beats, b =>
            {
                Assert.InRange(b.At, 0, scene.Seconds);
                Assert.Contains(Four, g => g.Id == b.Who);
                Assert.NotEqual(b.Who, b.Toward);
            });
            Assert.True(scene.Seconds < 40);
        }
    }

    [Fact]
    public void ListenersTurnToTheSpeaker()
    {
        TalkScene chat = Evening(Four).First(s => s.Kind == TalkKind.Chat);
        TalkBeat line = chat.Beats.First(b => b.Move is TalkMove.Speak or TalkMove.Explain);
        Assert.Contains(chat.Beats, b => b.Toward == line.Who && b.Who == line.Toward);
    }

    [Fact]
    public void AStoryMakesTheWholeTableLaughExceptItsTeller()
    {
        foreach (TalkScene story in Evening(Four).Where(s => s.Kind == TalkKind.Story))
        {
            int teller = story.Beats.Single(b => b.Move == TalkMove.Tell).Who;
            List<TalkBeat> laughs = story.Beats.Where(b => b.Move is TalkMove.Laugh or TalkMove.LaughBack or TalkMove.LaughSlap).ToList();
            Assert.Equal(Four.Select(g => g.Id).Where(i => i != teller), laughs.Select(l => l.Who).Order());
            Assert.True(laughs.Max(l => l.At) - laughs.Min(l => l.At) < 1);
        }
    }

    [Fact]
    public void MugsClinkTogetherAndOnlyThoseWhoHaveOneToast()
    {
        foreach (TalkScene toast in Evening(Four).Where(s => s.Kind == TalkKind.Toast))
        {
            List<TalkBeat> cheers = toast.Beats.Where(b => b.Move == TalkMove.Cheers).ToList();
            Assert.Equal(new[] { 0, 1, 3 }, cheers.Select(b => b.Who).Order());
            Assert.True(cheers.Max(b => b.At) - cheers.Min(b => b.At) < 0.1);
        }
    }

    [Fact]
    public void NobodyDrinksFromAnEmptyMug()
    {
        TalkGuest[] dry = { new(0), new(1), new(2) };
        Assert.DoesNotContain(Evening(dry).SelectMany(s => s.Beats), b => b.Move is TalkMove.Drink or TalkMove.Cheers or TalkMove.Pound or TalkMove.Raise or TalkMove.Eat);
    }

    [Fact]
    public void EveryGestureMatchesWhatLiesInFrontOfThePerson()
    {
        // Toutes les tablées possibles à deux et à trois, avec chaque objet : personne ne mange ses dés.
        TalkGuest Guest(int id, int what) => new(id, HasMug: what == 1, HasFood: what == 2, HasBottle: what == 3, Aside: (Belonging)(what % 5));
        for (int seed = 0; seed < 60; seed++)
        {
            TalkGuest[] guests = Enumerable.Range(0, 2 + (seed % 3)).Select(i => Guest(i, (seed + (i * 7)) % 15)).ToArray();
            bool dice = guests.Any(g => g.Aside == Belonging.Dice);
            foreach (TalkBeat beat in Evening(guests, seed: seed, count: 60).SelectMany(s => s.Beats))
            {
                Assert.True(TableTalk.Suits(guests[beat.Who], beat.Move, dice), $"{beat.Move} : {guests[beat.Who]}");
            }
        }
    }

    [Fact]
    public void DiceAreRolledInTurnAndNobodyEatsThem()
    {
        TalkGuest[] players = { new(0, HasMug: true, Aside: Belonging.Dice), new(1, HasFood: true), new(2) };
        List<TalkScene> games = Evening(players).Where(s => s.Kind == TalkKind.Dice).ToList();
        Assert.NotEmpty(games);
        Assert.All(games, g =>
        {
            List<TalkBeat> rolls = g.Beats.Where(b => b.Move == TalkMove.RollDice).ToList();
            Assert.Equal(2, rolls.Count);
            Assert.NotEqual(rolls[0].Who, rolls[1].Who);
            Assert.True(rolls[1].At >= rolls[0].At + TableTalk.Seconds[TalkMove.RollDice]);
        });
        Assert.DoesNotContain(Evening(Four), s => s.Kind == TalkKind.Dice);
    }

    [Theory]
    [InlineData(Belonging.Book, TalkMove.Read)]
    [InlineData(Belonging.Purse, TalkMove.CountCoins)]
    [InlineData(Belonging.Helmet, TalkMove.Polish)]
    public void WhatIsBroughtToTheTableIsUsed(Belonging aside, TalkMove move)
        => Assert.Contains(Evening(new TalkGuest[] { new(0, Aside: aside) }).SelectMany(s => s.Beats), b => b.Move == move);

    [Fact]
    public void ABottleIsPouredThenSipped()
    {
        List<TalkBeat> beats = Evening(new TalkGuest[] { new(0, HasBottle: true) }).SelectMany(s => s.Beats).ToList();
        Assert.Contains(beats, b => b.Move == TalkMove.Pour);
        Assert.Contains(beats, b => b.Move == TalkMove.Sip);
        Assert.DoesNotContain(beats, b => b.Move == TalkMove.Drink);
    }

    [Fact]
    public void NobodyPlaysDiceAloneAndOneSetIsEnough()
    {
        var random = new SeededRandom(3);
        Assert.DoesNotContain(Belonging.Dice, Enumerable.Range(0, 500).Select(_ => TableTalk.Unpack(random, 1, false)));
        Assert.DoesNotContain(Belonging.Dice, Enumerable.Range(0, 500).Select(_ => TableTalk.Unpack(random, 4, true)));
        Assert.Contains(Belonging.Dice, Enumerable.Range(0, 500).Select(_ => TableTalk.Unpack(random, 4, false)));
    }

    [Fact]
    public void ThoseWhoLostSomeoneDoNotLaugh()
    {
        List<TalkScene> evening = Evening(Four, somber: true).ToList();
        Assert.DoesNotContain(evening.SelectMany(s => s.Beats), b => b.Move is TalkMove.Laugh or TalkMove.LaughBack or TalkMove.LaughSlap or TalkMove.Cheers or TalkMove.Sway or TalkMove.Tell);
        Assert.Contains(evening.SelectMany(s => s.Beats), b => b.Move == TalkMove.Raise);
    }

    [Fact]
    public void SomeoneAloneTalksToNobody()
    {
        TalkGuest[] alone = { new(4, HasMug: true) };
        List<TalkScene> evening = Evening(alone).ToList();
        Assert.All(evening, s => Assert.True(s.Kind is TalkKind.Quiet or TalkKind.Music));
        Assert.DoesNotContain(Evening(alone, music: false), s => s.Kind == TalkKind.Music);
    }

    [Fact]
    public void NobodyIsInterruptedExceptToLaughOrToast()
    {
        foreach (TalkScene scene in Evening(Four))
        {
            foreach (IGrouping<int, TalkBeat> person in scene.Beats.GroupBy(b => b.Who))
            {
                foreach ((TalkBeat before, TalkBeat after) in person.Zip(person.Skip(1)))
                {
                    bool urgent = after.Move is TalkMove.Laugh or TalkMove.LaughBack or TalkMove.LaughSlap or TalkMove.Cheers;
                    Assert.True(urgent || after.At >= before.At + TableTalk.Seconds[before.Move] - 0.31);
                }
            }
        }
    }
}
