using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Town;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>Entraînement au village : fatigue plus lente, PD gardés.</summary>
public class TrainingTests
{
    private static readonly TrainingDefinition Breath = new("breath", "Souffle long", 40, 1, FatigueMultiplier: 0.75f);
    private static readonly TrainingDefinition Reserve = new("reserve", "Réserve", 60, 2, KeptDecisionPoints: 2);

    [Fact]
    public void Learning_NeedsRankAndGold_AndHappensOnce()
    {
        var training = new Training();
        var purse = new Purse(100);
        Assert.False(training.TryLearn(Breath, 0, purse));
        Assert.True(training.TryLearn(Breath, 1, purse));
        Assert.False(training.TryLearn(Breath, 1, purse));
        Assert.Equal(60, purse.Copper);
        Assert.Equal(0.75f, training.FatigueMultiplier(new[] { Breath, Reserve }));
        Assert.Equal(0, training.KeptDecisionPoints(new[] { Breath, Reserve }));
    }

    [Fact]
    public void FatigueMultiplier_SlowsCombatAndWalkingFatigue()
    {
        var stamina = new Stamina(new FatigueRules()) { FatigueMultiplier = 0.5f };
        stamina.Tire(20);
        Assert.Equal(90, stamina.Current);
    }

    [Fact]
    public void Reserve_KeepsUnspentDecisionPoints_ForTheNextTurn()
    {
        var hero = new Combatant(1, "Héros", "hero", Team.Players, 1, 30, 10, HexCoord.Zero, new[] { TestCards.Strike, TestCards.Parry, TestCards.PreparedBlow }, new SeededRandom(1)) { KeptDecisionPoints = 2 };
        Combatant monster = TestCards.Monster(new HexCoord(4, 0), hp: 50);
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, monster);
        Assert.Equal(10, hero.DecisionPoints);

        combat.EndTurn(hero);
        combat.EndTurn(monster);

        // 10 PD de base, +2 gardés (sur les 10 non dépensés).
        Assert.Equal(12, hero.DecisionPoints);
    }
}
