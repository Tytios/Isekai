using System.Linq;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.World;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>Sablier des tours et phase de préparation.</summary>
public class TurnClockTests
{
    [Fact]
    public void UnusedSeconds_CarryOver_UpToOneMinute()
    {
        var clock = new TurnClock(30, 60);

        clock.StartTurn();
        Assert.Equal(30, clock.Remaining);
        clock.Tick(10);
        clock.EndTurn();

        clock.StartTurn();
        Assert.Equal(50, clock.Remaining); // 20 reportées + 30
        clock.Tick(5);
        clock.EndTurn();

        clock.StartTurn();
        Assert.Equal(60, clock.Remaining); // 45 + 30, plafonné à 60
    }

    [Fact]
    public void Clock_ExpiresOnce_AndNextTurnStartsFresh()
    {
        var clock = new TurnClock(30, 60);
        clock.StartTurn();

        Assert.False(clock.Tick(29));
        Assert.True(clock.Tick(2));
        Assert.True(clock.IsExpired);
        Assert.False(clock.Tick(1)); // ne se déclenche qu'une fois
        clock.EndTurn();

        clock.StartTurn();
        Assert.Equal(30, clock.Remaining);
    }

    [Fact]
    public void Clock_DoesNotRun_BetweenTurns()
    {
        var clock = new TurnClock(30, 60);
        Assert.False(clock.Tick(100));
        Assert.Equal(0, clock.Remaining);
    }

    [Fact]
    public void Preparation_OffersFreeCellsAwayFromEnemies_AndLocksOnceStarted()
    {
        HexMap arena = TestCards.OpenField(5);
        var start = new HexCoord(-2, 0);
        var enemy = new HexCoord(0, 0);

        var choices = CombatArenaGenerator.StartChoices(arena, start, new[] { enemy }, 5);

        Assert.Contains(start, choices);
        Assert.DoesNotContain(new HexCoord(-1, 0), choices); // au contact du monstre
        Assert.All(choices, c => Assert.True(c.DistanceTo(start) <= 1));

        Combatant hero = TestCards.Hero(start);
        Combatant monster = TestCards.Monster(enemy);
        var combat = new CombatSession(arena, new[] { hero, monster }, new CombatRules(), new SeededRandom(7));
        HexCoord other = choices.First(c => c != start);

        Assert.False(combat.TryPlaceBeforeStart(hero, enemy)); // occupée
        Assert.True(combat.TryPlaceBeforeStart(hero, other));
        Assert.Equal(other, hero.Position);

        combat.Start();
        Assert.False(combat.TryPlaceBeforeStart(hero, start));
    }
}
