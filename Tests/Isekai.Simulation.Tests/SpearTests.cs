using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Hex;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>La lance : la ligne qu'on traverse, et l'arrêt qui attend celui qui approche.</summary>
public class SpearTests
{
    private static readonly CardDefinition Brace = new()
    {
        Id = "brace", Name = "Lance en arrêt", Kind = CardKind.Skill, Targeting = CardTargeting.Self, Cost = 3,
        Effects = new ICardEffect[] { new BraceEffect(7) },
    };

    private static readonly CardDefinition Skewer = new()
    {
        Id = "skewer", Name = "Embrochage", Cost = 6, MinRange = 1, MaxRange = 2,
        Effects = new ICardEffect[] { new AreaDamageEffect(5, AreaShape.Line, 2) },
    };

    private static readonly CardDefinition Charge = new()
    {
        Id = "charge", Name = "Charge", Cost = 3, MinRange = 2, MaxRange = 6, Effects = new ICardEffect[] { new ChargeEffect(4) },
    };

    private static (CombatSession Combat, Combatant Hero, Combatant Monster) Braced(HexCoord monsterCell, int hp = 30, params CardDefinition[] monsterCards)
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero, Brace);
        Combatant monster = TestCards.Monster(monsterCell, hp: hp, deck: monsterCards);
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, monster);
        Assert.True(combat.TryPlayCard(hero, TestCards.InHand(hero, Brace), null));
        combat.EndTurn(hero);
        return (combat, hero, monster);
    }

    [Fact]
    public void Brace_StopsTheFirstWhoComesWithinReach()
    {
        (CombatSession combat, Combatant hero, Combatant monster) = Braced(new HexCoord(4, 0));
        var stopped = new List<Combatant>();
        combat.Events.Subscribe<BraceStruckEvent>(e => stopped.Add(e.Target));

        Assert.True(combat.TryMove(monster, new HexCoord(1, 0)));

        Assert.Equal(new HexCoord(2, 0), monster.Position);
        Assert.Equal(30 - 7, monster.Hp);
        Assert.Equal(new[] { monster }, stopped);
        // La lance n'attend qu'une fois : le pas suivant est libre.
        Assert.Null(hero.Brace);
        combat.EndTurn(monster);
        combat.EndTurn(hero);
        Assert.True(combat.TryMove(monster, new HexCoord(1, 0)));
        Assert.Equal(new HexCoord(1, 0), monster.Position);
    }

    [Fact]
    public void Brace_BreaksACharge()
    {
        (CombatSession combat, Combatant hero, Combatant monster) = Braced(new HexCoord(4, 0), 30, Charge);
        int before = hero.Hp;

        Assert.True(combat.TryPlayCard(monster, TestCards.InHand(monster, Charge), hero));

        Assert.Equal(new HexCoord(2, 0), monster.Position);
        Assert.Equal(30 - 7, monster.Hp);
        Assert.Equal(before, hero.Hp);
    }

    [Fact]
    public void Brace_IgnoresWhoIsAlreadyClose_AndWhoWalksAway()
    {
        (CombatSession combat, Combatant hero, Combatant monster) = Braced(new HexCoord(1, 0));

        Assert.True(combat.TryMove(monster, new HexCoord(2, 0)));

        Assert.Equal(30, monster.Hp);
        Assert.NotNull(hero.Brace);
    }

    [Fact]
    public void Brace_EndsWithTheNextTurn()
    {
        (CombatSession combat, Combatant hero, Combatant monster) = Braced(new HexCoord(4, 0));
        combat.EndTurn(monster);

        Assert.Equal(hero, combat.Current);
        Assert.Null(hero.Brace);
    }

    [Fact]
    public void Brace_IsSeenInThePreview_WithoutTouchingTheRealFight()
    {
        (CombatSession combat, Combatant hero, Combatant monster) = Braced(new HexCoord(4, 0));
        CombatSession preview = combat.CreatePreview();
        Combatant ghost = preview.Combatants.First(c => c.Id == monster.Id);

        Assert.True(preview.TryMove(ghost, new HexCoord(1, 0)));

        Assert.Equal(30 - 7, ghost.Hp);
        Assert.Equal(30, monster.Hp);
        Assert.NotNull(hero.Brace);
        Assert.Equal(7, combat.BraceToll(monster, new HexCoord(2, 0)));
        Assert.Equal(0, combat.BraceToll(monster, new HexCoord(3, 0)));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void Skewer_GoesThroughTheWholeLine_WhicheverIsAimedAt(int aimed)
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero, Skewer);
        Combatant front = TestCards.Monster(new HexCoord(1, 0), hp: 30);
        Combatant behind = TestCards.Monster(new HexCoord(2, 0), hp: 30);
        Combatant beside = TestCards.Monster(new HexCoord(0, 1), hp: 30);
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, front, behind, beside);

        Assert.True(combat.TryPlayCard(hero, TestCards.InHand(hero, Skewer), aimed == 1 ? front : behind));

        Assert.Equal(25, front.Hp);
        Assert.Equal(25, behind.Hp);
        Assert.Equal(30, beside.Hp);
    }
}
