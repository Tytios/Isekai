using System.Linq;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Progression;
using Xunit;

namespace Isekai.Simulation.Tests;

public class WeaponExpertiseTests
{
    private static string FamilyOf(string id) => id.Split('_')[0];

    /// <summary>Un héros dont les <paramref name="trained"/> premières cartes d'épée ont beaucoup servi.</summary>
    private static HeroProgress Fighter(int trained)
    {
        string[] cards = Enumerable.Range(0, 10).Select(i => $"sword_{i}").Append("sword+shield_a").Append("bow_a").ToArray();
        var progress = new HeroProgress(new ProgressionRules(), 1, cards, cards.Take(3));
        progress.Apply(new CombatRewards(0, cards.Take(trained).ToDictionary(id => id, _ => new CardReward(999, 60))));
        return progress;
    }

    [Theory]
    [InlineData(0, ExpertiseRank.Novice)]
    [InlineData(1, ExpertiseRank.Initiate)]
    [InlineData(4, ExpertiseRank.Seasoned)]
    [InlineData(6, ExpertiseRank.Expert)]
    [InlineData(9, ExpertiseRank.Master)]
    public void Rank_ComesFromTheExperiencedCardsOfThatWeapon(int trained, ExpertiseRank rank)
    {
        HeroProgress progress = Fighter(trained);
        Assert.Equal(rank, WeaponExpertise.Of("sword", progress, FamilyOf).Rank);
        Assert.Equal(ExpertiseRank.Novice, WeaponExpertise.Of("bow", progress, FamilyOf).Rank);
    }

    [Fact]
    public void AMixedCard_CountsForBothWeapons()
    {
        HeroProgress progress = Fighter(11);
        Assert.Equal(11, WeaponExpertise.Of("sword", progress, FamilyOf).ExperiencedCards);
        Assert.Equal(1, WeaponExpertise.Of("shield", progress, FamilyOf).ExperiencedCards);
    }

    [Fact]
    public void Expertise_MakesTheGestureEasier_UpToAPoint()
    {
        var tuning = new DefenseTuning();
        double Window(int cards) => tuning.Eased(new WeaponExpertise("sword", cards).Ease).ParryWindow;

        Assert.Equal(tuning.ParryWindow, Window(0));
        Assert.True(Window(4) > Window(1) && Window(1) > Window(0));
        Assert.Equal(Window(8), Window(20));
        Assert.Equal(72, new WeaponExpertise("sword", 8).Bonus);
    }
}
