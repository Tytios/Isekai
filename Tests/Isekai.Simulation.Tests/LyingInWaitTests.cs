using System.Linq;
using Isekai.Simulation.AI;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Hex;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>Le coup préparé : il attend qu'on vienne, et ne frappe jamais dans le vide.</summary>
public class LyingInWaitTests
{
    private static readonly CardDefinition Ready = new()
    {
        Id = "ready", Name = "Coup préparé", Targeting = CardTargeting.Self, Cost = 5, Effects = new ICardEffect[] { new LyingInWaitEffect(8) },
    };

    private static (CombatSession Combat, Combatant Hero, Combatant Monster) Waiting(HexCoord at, int hp = 30)
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero, Ready, Ready);
        Combatant monster = TestCards.Monster(at, hp: hp);
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, monster);
        Assert.True(combat.TryPlayCard(hero, TestCards.InHand(hero, Ready), null));
        return (combat, hero, monster);
    }

    [Fact]
    public void It_waits_for_as_long_as_it_takes_and_strikes_whoever_comes()
    {
        (CombatSession combat, Combatant hero, Combatant monster) = Waiting(new HexCoord(4, 0));
        Assert.False(combat.TryPlayCard(hero, TestCards.InHand(hero, Ready), null));
        combat.EndTurn(hero);
        combat.EndTurn(monster);
        combat.EndTurn(hero);

        Assert.NotNull(hero.Brace);
        Assert.True(combat.TryMove(monster, new HexCoord(2, 0)));
        Assert.Equal(30, monster.Hp);
        Assert.True(combat.TryMove(monster, new HexCoord(1, 0)));
        Assert.Equal(22, monster.Hp);
        Assert.Null(hero.Brace);
    }

    [Fact]
    public void Whoever_was_already_there_is_struck_before_its_own_blow()
    {
        (CombatSession combat, Combatant hero, Combatant monster) = Waiting(new HexCoord(1, 0), hp: 8);
        combat.EndTurn(hero);
        CardInstance bite = monster.Cards.Hand.First(c => c.Definition.Kind == CardKind.Attack);

        Assert.True(combat.TryPlayCard(monster, bite, hero));

        Assert.False(monster.IsAlive);
        Assert.Equal(hero.MaxHp, hero.Hp);
    }

    [Fact]
    public void Beasts_do_not_see_it_coming()
    {
        (CombatSession combat, Combatant hero, Combatant monster) = Waiting(new HexCoord(3, 0));
        combat.EndTurn(hero);
        MonsterBrain.PlayTurn(combat, monster);

        Assert.Equal(22, monster.Hp);
    }
}
