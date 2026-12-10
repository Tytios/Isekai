using Isekai.Simulation.Combat;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Progression;
using Isekai.Simulation.World;
using Xunit;

namespace Isekai.Simulation.Tests;

public class FatigueAndFogTests
{
    private static readonly FatigueRules Rules = new();

    [Theory]
    [InlineData(100, FatigueStage.Rested)]
    [InlineData(60, FatigueStage.Rested)]
    [InlineData(59, FatigueStage.Tired)]
    [InlineData(29, FatigueStage.Weary)]
    [InlineData(1, FatigueStage.Weary)]
    [InlineData(0, FatigueStage.Exhausted)]
    public void Stage_FollowsThresholds(int stamina, FatigueStage expected)
        => Assert.Equal(expected, Rules.StageFor(stamina));

    [Fact]
    public void Effects_StackWithStages()
    {
        var stamina = new Stamina(Rules);
        Assert.Equal(0, stamina.DecisionPointPenalty);
        Assert.Equal(1f, stamina.WalkSpeedMultiplier);
        Assert.True(stamina.CanEngage);

        stamina.Spend(50);
        Assert.Equal(FatigueStage.Tired, stamina.Stage);
        Assert.Equal(2, stamina.DecisionPointPenalty);
        Assert.Equal(0.75f, stamina.WalkSpeedMultiplier);
        Assert.Equal(0, stamina.ExhaustionCards);

        stamina.Spend(30);
        Assert.Equal(FatigueStage.Weary, stamina.Stage);
        Assert.Equal(2, stamina.ExhaustionCards);
        Assert.Equal(2, stamina.DecisionPointPenalty);

        stamina.Spend(500);
        Assert.Equal(0, stamina.Current);
        Assert.False(stamina.CanEngage);
    }

    [Fact]
    public void CampRest_RecoversLessThanFull_AndNeverLowers()
    {
        var stamina = new Stamina(Rules, 10);
        stamina.RestAtCamp();
        Assert.Equal(80, stamina.Current);

        var fresh = new Stamina(Rules, 95);
        fresh.RestAtCamp();
        Assert.Equal(95, fresh.Current);

        fresh.Recover(50);
        Assert.Equal(100, fresh.Current);
    }

    [Fact]
    public void LongWalks_SlowlyTire()
    {
        var stamina = new Stamina(Rules);
        for (int i = 0; i < Rules.ExplorationStepsPerPoint - 1; i++)
        {
            Assert.False(stamina.WalkStep());
        }

        Assert.True(stamina.WalkStep());
        Assert.Equal(99, stamina.Current);
    }

    [Fact]
    public void CombatFatigue_CountsCardsStepsAndBaseCost()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant monster = TestCards.Monster(new HexCoord(4, 0), hp: 30);
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, monster);

        // 3 pas (2 points), puis une carte.
        Assert.True(combat.TryMove(hero, new HexCoord(3, 0)));
        Assert.True(combat.TryPlayCard(hero, TestCards.InHand(hero, TestCards.Strike), monster));

        Assert.Equal(3, hero.StepsMoved);
        Assert.Equal(Rules.CombatCost + Rules.CardPlayedCost + 2, Rules.CombatFatigue(combat, hero));
    }

    [Fact]
    public void Fog_SeesWithinRangeAndSight_AndRemembersExplored()
    {
        HexMap map = TestCards.OpenField(6);
        var trees = new HexCoord(1, 0);
        map[trees] = new HexCell(HexTerrain.Grass, HexFeature.Trees);
        var fog = new FogOfWar(map);

        Assert.True(fog.Update(HexCoord.Zero, 3));
        Assert.Equal(CellVisibility.Visible, fog.StateOf(new HexCoord(0, 3)));
        Assert.Equal(CellVisibility.Visible, fog.StateOf(trees));
        Assert.Equal(CellVisibility.Unexplored, fog.StateOf(new HexCoord(2, 0)));
        Assert.Equal(CellVisibility.Unexplored, fog.StateOf(new HexCoord(0, 4)));

        // En s'éloignant, ce qui a été vu reste exploré.
        Assert.True(fog.Update(new HexCoord(-3, 0), 3));
        Assert.Equal(CellVisibility.Explored, fog.StateOf(new HexCoord(0, 3)));
        Assert.False(fog.Update(new HexCoord(-3, 0), 3));
    }

    [Fact]
    public void Fog_RevealAndAlwaysVisibleZones()
    {
        HexMap map = TestCards.OpenField(8);
        var fog = new FogOfWar(map);
        fog.AddAlwaysVisible(HexCoord.Range(new HexCoord(6, 0), 1));
        fog.Update(HexCoord.Zero, 2);

        Assert.True(fog.IsVisible(new HexCoord(6, 0)));

        fog.Reveal(HexCoord.Range(new HexCoord(0, 5), 1));
        Assert.True(fog.IsVisible(new HexCoord(0, 5)));

        fog.Update(HexCoord.Zero, 2);
        Assert.Equal(CellVisibility.Explored, fog.StateOf(new HexCoord(0, 5)));
        Assert.True(fog.IsVisible(new HexCoord(6, 0)));
    }
}
