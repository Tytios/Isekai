using System.Linq;
using Isekai.Simulation.AI;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;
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
    public void Whoever_stays_close_and_does_nothing_is_struck_before_the_next_turn()
    {
        (CombatSession combat, Combatant hero, Combatant monster) = Waiting(new HexCoord(1, 0));
        combat.EndTurn(hero);
        Assert.Equal(30, monster.Hp);
        combat.EndTurn(monster);

        Assert.Equal(22, monster.Hp);
        Assert.Null(hero.Brace);
    }

    [Fact]
    public void Between_several_it_takes_the_first_clockwise_from_noon()
    {
        HexCoord[] around = { new(1, -1), new(1, 0), new(0, 1), new(-1, 1), new(-1, 0), new(0, -1) };
        Assert.Equal(new double[] { 1, 3, 5, 7, 9, 11 }, around.Select(c => HexCoord.Zero.ClockTo(c)));
        Assert.Equal(0, HexCoord.Zero.ClockTo(new HexCoord(1, -2)));

        Combatant hero = TestCards.Hero(HexCoord.Zero, Ready, Ready);
        Combatant[] foes = new[] { around[5], around[3], around[1] }.Select((at, i) => new Combatant(i + 2, "Monstre", "monster", Team.Monsters, 1, 30, 10, at, new[] { TestCards.Bite }, new SeededRandom(2), new AiProfile())).ToArray();
        CombatSession combat = TestCards.Start(TestCards.OpenField(), foes.Prepend(hero).ToArray());
        Assert.True(combat.TryPlayCard(hero, TestCards.InHand(hero, Ready), null));
        Assert.Same(foes[2], combat.WaitingPrey(hero));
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
