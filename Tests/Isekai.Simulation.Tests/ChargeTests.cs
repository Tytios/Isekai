using Isekai.Simulation.AI;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Hex;
using Isekai.Simulation.World;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>Loup alpha : charge en combat et territoire en exploration.</summary>
public class ChargeTests
{
    private static readonly CardDefinition Charge = new()
    {
        Id = "charge", Name = "Charge", Cost = 5, MinRange = 2, MaxRange = 4, Effects = new ICardEffect[] { new ChargeEffect(4) },
    };

    [Fact]
    public void Charge_RushesToContact_AndHitsHarderWithMomentum()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero, Charge);
        Combatant monster = TestCards.Monster(new HexCoord(4, 0), hp: 30);
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, monster);

        Assert.True(combat.TryPlayCard(hero, TestCards.InHand(hero, Charge), monster));
        Assert.Equal(new HexCoord(3, 0), hero.Position);
        // 4 de base + 3 cases d'élan.
        Assert.Equal(30 - 7, monster.Hp);
    }

    [Fact]
    public void Charge_StopsBeforeAnObstacle_WithoutHitting()
    {
        HexMap field = TestCards.OpenField();
        field[new HexCoord(2, 0)] = new HexCell(HexTerrain.Water);
        Combatant hero = TestCards.Hero(HexCoord.Zero, Charge);
        Combatant monster = TestCards.Monster(new HexCoord(4, 0), hp: 30);
        CombatSession combat = TestCards.Start(field, hero, monster);

        Assert.Equal(0, Charge.Effects[0].Score(combat, hero, monster));
        combat.TryPlayCard(hero, TestCards.InHand(hero, Charge), monster);
        Assert.Equal(new HexCoord(1, 0), hero.Position);
        Assert.Equal(30, monster.Hp);
    }

    /// <summary>L'eau coupe la ligne de charge : il contourne, au lieu d'attendre à quatre cases un élan qui n'arrivera jamais.</summary>
    [Fact]
    public void BlockedCharge_DoesNotLeaveBothSidesWaiting()
    {
        HexMap field = TestCards.OpenField();
        field[new HexCoord(2, 0)] = new HexCell(HexTerrain.Water);
        Combatant hero = TestCards.Hero(HexCoord.Zero, Charge, TestCards.Strike);
        Combatant dummy = TestCards.Monster(new HexCoord(4, 0), hp: 12, ai: new AiProfile { IsHelpless = true });
        CombatSession combat = TestCards.Start(field, hero, dummy);

        for (int turn = 0; turn < 20 && !combat.IsOver; turn++)
        {
            MonsterBrain.PlayTurn(combat, combat.Current!);
        }

        Assert.False(dummy.IsAlive);
    }

    [Fact]
    public void TerritorialMonster_DefendsOnlyItsDomain()
    {
        Assert.True(ExplorationAi.Defends(HexCoord.Zero, new HexCoord(3, 0), 3));
        Assert.False(ExplorationAi.Defends(HexCoord.Zero, new HexCoord(4, 0), 3));
        Assert.False(ExplorationAi.Defends(HexCoord.Zero, HexCoord.Zero, 0));
    }
}
