using Isekai.Simulation.Cards;
using Isekai.Simulation.Common;
using Xunit;

namespace Isekai.Simulation.Tests;

public class CardPilesTests
{
    [Fact]
    public void RefillHand_WithSmallDeck_PutsWholeDeckInHand()
    {
        var piles = new CardPiles(new[] { TestCards.Strike, TestCards.Parry, TestCards.PreparedBlow }, new SeededRandom(1));

        piles.RefillHand(6, new SeededRandom(1));

        Assert.Equal(3, piles.Hand.Count);
        Assert.Empty(piles.DrawPile);
    }

    [Fact]
    public void PlayedCards_ComeBackThroughTheDiscard()
    {
        var random = new SeededRandom(3);
        var piles = new CardPiles(new[] { TestCards.Strike, TestCards.Parry }, random);
        piles.RefillHand(6, random);
        CardInstance played = piles.Hand[0];

        piles.RemovePlayed(played);
        Assert.Single(piles.Discard);

        piles.RefillHand(6, random);
        Assert.Equal(2, piles.Hand.Count);
        Assert.Contains(played, piles.Hand);
        Assert.Empty(piles.Discard);
    }

    [Fact]
    public void ExhaustedCards_LeaveTheCombat()
    {
        var random = new SeededRandom(3);
        var piles = new CardPiles(new[] { TestCards.SpitStatus }, random);
        piles.RefillHand(6, random);

        piles.RemovePlayed(piles.Hand[0]);

        Assert.Single(piles.Exhausted);
        Assert.Empty(piles.Discard);
    }

    [Fact]
    public void FullHand_DrawsNothing_AndSendsImposedCardsToDiscard()
    {
        var random = new SeededRandom(3);
        var deck = new[] { TestCards.Strike, TestCards.Strike, TestCards.Parry, TestCards.Parry, TestCards.Bite, TestCards.Bite, TestCards.Spit };
        var piles = new CardPiles(deck, random);
        piles.RefillHand(6, random);
        Assert.Equal(6, piles.Hand.Count);
        Assert.Single(piles.DrawPile);

        PileDestination actual = piles.Add(new CardInstance(TestCards.SpitStatus), PileDestination.Hand, 6, random);

        Assert.Equal(PileDestination.Discard, actual);
        Assert.Equal(6, piles.Hand.Count);
    }
}
