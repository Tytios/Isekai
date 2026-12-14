using System.Linq;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>Aventuriers alliés du héros en combat (§10).</summary>
public class AllyTests
{
    private static Combatant Ally(HexCoord position, int hp = 20)
        => new(5, "Brann", "barbarian", Team.Players, 3, hp, 10, position, new[] { TestCards.Bite }, new SeededRandom(5), new AiProfile());

    [Fact]
    public void HeroFalling_LosesTheFight_EvenIfAnAllyStands()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant ally = Ally(new HexCoord(-1, 0));
        Combatant monster = TestCards.Monster(new HexCoord(1, 0), hp: 50);
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, ally, monster);

        combat.DealDamage(monster, hero, 100);

        Assert.True(combat.IsOver);
        Assert.Equal(CombatOutcome.Defeat, combat.Outcome);
        Assert.True(ally.IsAlive);
    }

    [Fact]
    public void AllyFalling_DoesNotEndTheFight_AndMonstersSeeItAsAnEnemy()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant ally = Ally(new HexCoord(-1, 0));
        Combatant monster = TestCards.Monster(new HexCoord(1, 0), hp: 50);
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, ally, monster);

        Assert.Contains(ally, combat.EnemiesOf(monster));
        combat.DealDamage(monster, ally, 100);
        Assert.False(combat.IsOver);

        combat.DealDamage(hero, monster, 100);
        Assert.Equal(CombatOutcome.Victory, combat.Outcome);
    }
}
