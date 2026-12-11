using Isekai.Simulation.AI;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>Intentions annoncées par les monstres pendant le tour du héros.</summary>
public class MonsterIntentTests
{
    [Fact]
    public void DistantMonster_AnnouncesItsAttack_EvenOutOfRange()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant wolf = TestCards.Monster(new HexCoord(5, 0), deck: new[] { TestCards.Bite });
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, wolf);

        MonsterIntent intent = MonsterBrain.Intent(combat, wolf);

        Assert.Equal(MonsterIntentKind.Attack, intent.Kind);
        Assert.Same(TestCards.Bite, intent.Card);
        Assert.Same(hero, intent.Target);
    }

    [Fact]
    public void Slime_AnnouncesItsSpit_WhenItPrefersStatusCards()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant slime = TestCards.Monster(new HexCoord(2, 0), ai: new AiProfile { StatusPreference = 10 }, deck: new[] { TestCards.Bite, TestCards.Spit });
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, slime);

        MonsterIntent intent = MonsterBrain.Intent(combat, slime);

        Assert.Equal(MonsterIntentKind.Debuff, intent.Kind);
        Assert.Same(TestCards.Spit, intent.Card);
    }

    [Fact]
    public void WoundedCautiousMonster_AnnouncesItsFlight()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant wolf = TestCards.Monster(new HexCoord(2, 0), hp: 10, ai: new AiProfile { FleeHealthRatio = 0.5f });
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, wolf);
        combat.DealDamage(hero, wolf, 6);

        Assert.Equal(MonsterIntentKind.Flee, MonsterBrain.Intent(combat, wolf).Kind);
    }

    [Fact]
    public void LoneWolf_AnnouncesADodge_ButNotWhenHuntingInAPack()
    {
        var profile = new AiProfile { Instinct = true, PackTactics = true };
        Combatant Wolf(int id, HexCoord position) => new(id, "Loup", "wolf", Team.Monsters, 1, 30, 10, position, new[] { TestCards.Bite }, new SeededRandom(id), profile);

        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant lone = Wolf(2, new HexCoord(1, 0));
        CombatSession alone = TestCards.Start(TestCards.OpenField(), hero, lone);
        alone.TryPlayCard(hero, TestCards.InHand(hero, TestCards.PreparedBlow), lone);
        Assert.Equal(MonsterIntentKind.Dodge, MonsterBrain.Intent(alone, lone).Kind);

        Combatant hero2 = TestCards.Hero(HexCoord.Zero);
        Combatant first = Wolf(3, new HexCoord(1, 0));
        Combatant second = Wolf(4, new HexCoord(0, 3));
        CombatSession pack = TestCards.Start(TestCards.OpenField(), hero2, first, second);
        pack.TryPlayCard(hero2, TestCards.InHand(hero2, TestCards.PreparedBlow), first);
        Assert.Equal(MonsterIntentKind.Attack, MonsterBrain.Intent(pack, first).Kind);
    }

    [Fact]
    public void MonsterWithAPreparedStrike_AnnouncesIt()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant monster = TestCards.Monster(new HexCoord(1, 0), deck: new[] { TestCards.PreparedBlow });
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, monster);
        combat.EndTurn(hero);
        Assert.True(combat.TryPlayCard(monster, TestCards.InHand(monster, TestCards.PreparedBlow), hero));

        MonsterIntent intent = MonsterBrain.Intent(combat, monster);

        Assert.Equal(MonsterIntentKind.Prepared, intent.Kind);
        Assert.Same(TestCards.PreparedBlow, intent.Card);
        Assert.Same(hero, intent.Target);
    }
}
