using System.Linq;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Saves;
using Isekai.Simulation.Town;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>Graver un trait de bête dans une carte.</summary>
public class CardTraitTests
{
    private static readonly CardTrait SecondBite = new("second", "Second coup", "") { Echo = 0.4f };

    [Fact]
    public void Echo_StrikesRightAfterTheFirstBlow()
    {
        var effects = SecondBite.Engrave(new ICardEffect[] { new DamageEffect(5, Hits: 2), new PushEffect(2) });
        Assert.Equal(new DamageEffect(2), effects[1]);
        Assert.IsType<PushEffect>(effects[2]);
        Assert.Equal(1, Assert.IsType<DamageEffect>(SecondBite.Engrave(new ICardEffect[] { new DamageEffect(1) })[1]).Amount);
    }

    [Fact]
    public void Extra_ComesAfterTheCard()
    {
        var trait = new CardTrait("skin", "Peau", "") { Extra = new ICardEffect[] { new BlockEffect(3) } };
        Assert.Equal(new ICardEffect[] { new DamageEffect(5), new BlockEffect(3) }, trait.Engrave(new ICardEffect[] { new DamageEffect(5) }));
    }

    [Fact]
    public void OnlyBlowsCanBeEngraved()
    {
        Assert.True(CardTrait.CanHold(TestCards.Bite));
        Assert.False(CardTrait.CanHold(TestCards.Spit));
    }

    [Fact]
    public void Engraving_IsUnique_Saved_AndFollowsTheEvolution()
    {
        var hero = new HeroProgress(new ProgressionRules(), 3, new[] { "slash", "thrust" }, new[] { "slash" });
        Assert.False(hero.TryEngrave("unknown", "second"));
        Assert.True(hero.TryEngrave("slash", "second"));
        Assert.False(hero.TryEngrave("slash", "skin"));

        HeroSave save = SaveCodec.Capture(hero, 10, 10, HexCoord.Zero);
        HeroProgress loaded = HeroProgress.FromSave(new ProgressionRules(), save);
        Assert.Equal("second", loaded.Card("slash").Trait);
        Assert.Null(loaded.Card("thrust").Trait);

        Assert.True(loaded.TryEvolve("slash", "great_slash", 1));
        Assert.Equal("second", loaded.Card("great_slash").Trait);
    }

    [Fact]
    public void Fee_IsWhatTheCapitalWouldHaveKept()
        => Assert.All(Enumerable.Range(1, 40), level => Assert.True(ManaCores.ExtractionFee(level) is > 0 and var fee && fee < System.Math.Max(2, ManaCores.Payment(level))));
}
