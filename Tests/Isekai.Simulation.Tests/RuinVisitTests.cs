using System;
using System.Linq;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.World;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>Lancers de dés et visite des ruines.</summary>
public class RuinVisitTests
{
    private static readonly RuinVisitor Novice = new(1, false, false, false, false);

    [Fact]
    public void Draw_IsTheSameForTheSamePlace_AndDiffersElsewhere()
    {
        int[] Three(SeededRandom random) => new[] { random.Next(0, 1000), random.Next(0, 1000), random.Next(0, 1000) };
        Assert.Equal(Three(Draw.For(7, "ruin", 3, -2)), Three(Draw.For(7, "ruin", 3, -2)));
        Assert.NotEqual(Three(Draw.For(7, "ruin", 3, -2)), Three(Draw.For(7, "ruin", -2, 3)));
        Assert.NotEqual(Three(Draw.For(7, "ruin", 3, -2)), Three(Draw.For(8, "ruin", 3, -2)));
        Assert.NotEqual(Three(Draw.For(7, "ruin", 1)), Three(Draw.For(7, "brawl", 1)));
    }

    [Fact]
    public void DoubleOne_AlwaysFails_AndDoubleSix_AlwaysSucceeds()
    {
        Assert.False(new DiceRoll(1, 1, 20, 5).Success);
        Assert.True(new DiceRoll(6, 6, -20, 15).Success);
        Assert.True(new DiceRoll(3, 4, 1, 8).Success);
        Assert.False(new DiceRoll(3, 4, 0, 8).Success);
    }

    [Theory]
    [InlineData(7, 58)]
    [InlineData(8, 42)]
    [InlineData(9, 28)]
    [InlineData(99, 3)]
    [InlineData(-9, 97)]
    public void Chance_IsWhatTheDiceSay(int target, int percent)
        => Assert.Equal(percent, new DiceCheck(target, Array.Empty<DiceBonus>()).Chance);

    [Fact]
    public void AnnouncedChance_MatchesManyRolls()
    {
        var check = new DiceCheck(8, new[] { new DiceBonus("carte", 1), new DiceBonus("rien", 0) });
        Assert.Single(check.Bonuses);
        var random = new SeededRandom(3);
        double won = Enumerable.Range(0, 20000).Count(_ => check.Roll(random).Success) / 200.0;
        Assert.InRange(won, check.Chance - 2, check.Chance + 2);
    }

    [Fact]
    public void Difficulty_And_Danger_MakeItHarder_PreparationMakesItEasier()
    {
        int Chance(Difficulty difficulty, int danger, RuinVisitor visitor) => RuinVisit.Weigh(difficulty, danger, visitor).Chance;
        Assert.True(Chance(Difficulty.Gentle, 0, Novice) > Chance(Difficulty.Normal, 0, Novice));
        Assert.True(Chance(Difficulty.Normal, 0, Novice) > Chance(Difficulty.Harsh, 0, Novice));
        Assert.True(Chance(Difficulty.Normal, 0, Novice) > Chance(Difficulty.Normal, 2, Novice));
        Assert.True(Chance(Difficulty.Normal, 0, Novice with { KnowsPlace = true }) > Chance(Difficulty.Normal, 0, Novice));
        Assert.True(Chance(Difficulty.Normal, 0, Novice with { IsNight = true }) < Chance(Difficulty.Normal, 0, Novice));
        // Même au pire, ce n'est jamais perdu d'avance ; même au mieux, jamais gagné.
        Assert.InRange(Chance(Difficulty.Harsh, 2, Novice with { IsNight = true, IsWorn = true }), 1, 50);
        Assert.InRange(Chance(Difficulty.Gentle, 0, new RuinVisitor(20, true, true, false, false)), 50, 99);
    }

    [Fact]
    public void Alpha_IsTheNearestSpecies_TheHeroCanFace()
    {
        var ruin = new HexCoord(4, 0);
        var lairs = new[] { (new HexCoord(5, 0), "dragon", 40), (new HexCoord(6, 0), "wolf", 4), (new HexCoord(9, 0), "goblin", 1) };
        Assert.Equal("wolf", RuinVisit.AlphaSpecies(ruin, lairs, 6));
        Assert.Equal("goblin", RuinVisit.AlphaSpecies(ruin, lairs, 3));
        Assert.Null(RuinVisit.AlphaSpecies(ruin, lairs, 0));
        Assert.True(RuinVisit.AlphaLevel(Difficulty.Harsh, 5, 2) > RuinVisit.AlphaLevel(Difficulty.Normal, 5, 0));
        Assert.True(RuinVisit.AlphaLevel(Difficulty.Normal, 5, 0) > RuinVisit.AlphaLevel(Difficulty.Gentle, 5, 0));
        Assert.True(RuinVisit.Underlings(Difficulty.Harsh, 6, 3) > RuinVisit.Underlings(Difficulty.Normal, 6, 3));
        Assert.True(RuinVisit.AlphaLevel(Difficulty.Gentle, 1, 0) >= 2);
    }
}
