using System.Linq;
using Isekai.Simulation.AI;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Xunit;

namespace Isekai.Simulation.Tests;

public class MonsterBrainTests
{
    [Fact]
    public void Monster_ApproachesAndBites_InOneTurn()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant wolf = TestCards.Monster(new HexCoord(5, 0));
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, wolf);
        combat.EndTurn(hero);

        MonsterBrain.PlayTurn(combat, wolf);

        Assert.Equal(1, wolf.Position.DistanceTo(hero.Position));
        Assert.Equal(27, hero.Hp);
        Assert.Same(hero, combat.Current);
    }

    [Fact]
    public void Slime_PrefersSpitting_WhenHeroHasNoSpitYet()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        var profile = new AiProfile { StatusPreference = 10 };
        Combatant slime = TestCards.Monster(new HexCoord(1, 0), ai: profile, deck: new[] { TestCards.Bite, TestCards.Spit });
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, slime);
        combat.EndTurn(hero);

        CombatDecision first = MonsterBrain.Decide(combat, slime);

        Assert.Equal(CombatDecisionKind.PlayCard, first.Kind);
        Assert.Same(TestCards.Spit, first.Card!.Definition);
    }

    [Fact]
    public void WoundedCautiousMonster_RunsToAnExitAndFlees()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        var cautious = new AiProfile { FleeHealthRatio = 0.5f };
        Combatant wolf = TestCards.Monster(new HexCoord(2, 0), hp: 10, ai: cautious);
        CombatSession combat = TestCards.Start(TestCards.OpenField(3), hero, wolf);
        combat.DealDamage(hero, wolf, 6);
        combat.EndTurn(hero);

        MonsterBrain.PlayTurn(combat, wolf);
        Assert.True(wolf.IsFleeing);

        combat.EndTurn(hero);
        Assert.True(wolf.HasFled);
        Assert.Equal(CombatOutcome.Victory, combat.Outcome);
    }

    [Fact]
    public void Monster_StepsOutOfAVisiblePreparedStrike()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant wolf = TestCards.Monster(new HexCoord(1, 0), hp: 30, ai: new AiProfile { Instinct = true });
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, wolf);
        combat.TryPlayCard(hero, TestCards.InHand(hero, TestCards.PreparedBlow), wolf);
        combat.EndTurn(hero);

        var moves = TestCards.Record<CombatantMovedEvent>(combat);
        var hits = TestCards.Record<DamageDealtEvent>(combat);
        MonsterBrain.PlayTurn(combat, wolf);

        // Il mord puisqu'il en a les moyens, puis recule une seule fois : pas d'aller-retour.
        Assert.True(wolf.Position.DistanceTo(hero.Position) > 1);
        Assert.Contains(hits, h => h.Source == wolf);
        Assert.Single(moves, m => m.Combatant == wolf);
    }

    [Fact]
    public void Monster_KillsRatherThanDodging()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant wolf = TestCards.Monster(new HexCoord(1, 0), hp: 5, ai: new AiProfile { Instinct = true, FleeHealthRatio = 0.9f }, deck: new[] { TestCards.Bite, TestCards.Bite });
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, wolf);
        combat.DealDamage(wolf, hero, 25);
        combat.TryPlayCard(hero, TestCards.InHand(hero, TestCards.PreparedBlow), wolf);

        // Une morsure ne suffit pas (5 PV) : c'est la paire qui tue, et elle est annoncée.
        Assert.Equal(MonsterIntentKind.Attack, MonsterBrain.Intent(combat, wolf).Kind);
        combat.EndTurn(hero);
        MonsterBrain.PlayTurn(combat, wolf);

        Assert.False(hero.IsAlive);
    }

    [Fact]
    public void Monster_WalksUpToFinishItsPrey()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant wolf = TestCards.Monster(new HexCoord(3, 0), ai: new AiProfile { Instinct = true });
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, wolf);
        combat.DealDamage(wolf, hero, 28);
        combat.EndTurn(hero);

        MonsterBrain.PlayTurn(combat, wolf);

        Assert.False(hero.IsAlive);
    }

    [Fact]
    public void RangedMonster_InRange_DoesNotMove()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant spitter = TestCards.Monster(new HexCoord(3, 0), deck: new[] { TestCards.Spit });
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, spitter);
        combat.EndTurn(hero);
        var moves = TestCards.Record<CombatantMovedEvent>(combat);

        MonsterBrain.PlayTurn(combat, spitter);

        Assert.Empty(moves);
    }

    [Fact]
    public void PlayTurn_AlwaysEndsTheTurn()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant monster = TestCards.Monster(new HexCoord(5, -5));
        HexMap map = TestCards.OpenField();
        CombatSession combat = TestCards.Start(map, hero, monster);
        combat.EndTurn(hero);

        MonsterBrain.PlayTurn(combat, monster);

        Assert.Same(hero, combat.Current);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void Monster_WearsDownAGuardThatStopsEachBlow(int bites)
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant goblin = TestCards.Monster(new HexCoord(1, 0), deck: Enumerable.Repeat(TestCards.Bite, bites).ToArray());
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, goblin);
        Assert.True(combat.TryPlayCard(hero, TestCards.InHand(hero, TestCards.Parry), null));
        combat.EndTurn(hero);
        var hits = TestCards.Record<DamageDealtEvent>(combat);

        MonsterBrain.PlayTurn(combat, goblin);

        // 5 de parade contre 3 dégâts : une morsure seule n'entame rien, la seconde passe.
        Assert.Equal(bites, hits.Count);
        Assert.Equal(bites == 1 ? 30 : 29, hero.Hp);
    }

    [Fact]
    public void Monster_PrefersTheUnguardedTarget()
    {
        Combatant guarded = TestCards.Hero(HexCoord.Zero);
        var open = new Combatant(3, "Ami", "friend", Team.Players, 1, 30, 10, new HexCoord(1, -1), new[] { TestCards.Strike }, new SeededRandom(3));
        Combatant goblin = TestCards.Monster(new HexCoord(1, 0));
        CombatSession combat = TestCards.Start(TestCards.OpenField(), guarded, open, goblin);
        combat.TryPlayCard(guarded, TestCards.InHand(guarded, TestCards.Parry), null);
        while (combat.Current != goblin)
        {
            combat.EndTurn(combat.Current!);
        }

        MonsterBrain.PlayTurn(combat, goblin);

        Assert.Equal(30, guarded.Hp);
        Assert.Equal(27, open.Hp);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CunningMonster_GoesForTheWounded(bool cunning)
    {
        Combatant fresh = TestCards.Hero(HexCoord.Zero);
        var hurt = new Combatant(3, "Ami", "friend", Team.Players, 1, 30, 10, new HexCoord(1, -1), new[] { TestCards.Strike }, new SeededRandom(3));
        Combatant wolf = TestCards.Monster(new HexCoord(1, 0), ai: new AiProfile { Instinct = cunning });
        CombatSession combat = TestCards.Start(TestCards.OpenField(), fresh, hurt, wolf);
        combat.DealDamage(wolf, hurt, 15);
        while (combat.Current != wolf)
        {
            combat.EndTurn(combat.Current!);
        }

        Assert.Same(cunning ? hurt : fresh, MonsterBrain.Decide(combat, wolf).Target);
    }

    [Fact]
    public void FleeingMonster_BitesOnItsWayOut()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant wolf = TestCards.Monster(new HexCoord(1, 0), hp: 10, ai: new AiProfile { FleeHealthRatio = 0.5f });
        CombatSession combat = TestCards.Start(TestCards.OpenField(3), hero, wolf);
        combat.DealDamage(hero, wolf, 6);
        combat.EndTurn(hero);

        MonsterBrain.PlayTurn(combat, wolf);

        Assert.Equal(27, hero.Hp);
        Assert.True(wolf.IsFleeing);
    }

    [Fact]
    public void FleeingMonster_KeepsEnoughToGetAway()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        // Mordre ne laisserait pas de quoi rejoindre le bord : il part sans demander son reste.
        var slow = new CardDefinition { Id = "slow_bite", Name = "Morsure lente", Cost = 10, Effects = new ICardEffect[] { new DamageEffect(3) } };
        Combatant wolf = TestCards.Monster(new HexCoord(1, 0), hp: 10, ai: new AiProfile { FleeHealthRatio = 0.5f }, deck: slow);
        CombatSession combat = TestCards.Start(TestCards.OpenField(3), hero, wolf);
        combat.DealDamage(hero, wolf, 6);
        combat.EndTurn(hero);

        MonsterBrain.PlayTurn(combat, wolf);

        Assert.Equal(30, hero.Hp);
        Assert.True(wolf.IsFleeing);
    }

    [Fact]
    public void Brute_PunchesThenStepsBackToThrow_WithoutDancing()
    {
        var boulder = new CardDefinition { Id = "boulder", Name = "Rocher", Cost = 4, MinRange = 2, MaxRange = 4, Effects = new ICardEffect[] { new DamageEffect(3) } };
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant yeti = TestCards.Monster(new HexCoord(1, 0), ai: new AiProfile { SeeksContact = true }, deck: new[] { TestCards.Bite, boulder });
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, yeti);
        combat.EndTurn(hero);
        var moves = TestCards.Record<CombatantMovedEvent>(combat);

        MonsterBrain.PlayTurn(combat, yeti);

        Assert.Equal(24, hero.Hp);
        Assert.Single(moves);
    }

    [Fact]
    public void Monster_StrikesFromTheHigherGround()
    {
        HexMap map = TestCards.OpenField();
        var knoll = new HexCoord(1, -1);
        map[knoll] = map[knoll] with { Height = 1 };
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant wolf = TestCards.Monster(new HexCoord(3, -1));
        CombatSession combat = TestCards.Start(map, hero, wolf);
        combat.EndTurn(hero);

        MonsterBrain.PlayTurn(combat, wolf);

        Assert.Equal(knoll, wolf.Position);
    }

    /// <summary>Un coup préparé qui ne touche jamais finit par ne plus tenter personne.</summary>
    [Fact]
    public void PreparedStrike_LosesItsAppeal_AfterHittingNothing()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero, TestCards.PreparedBlow, TestCards.PreparedBlow);
        Combatant foe = TestCards.Monster(new HexCoord(1, 0), hp: 60);
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, foe);
        var effect = new PrepareStrikeEffect(10);
        int before = effect.Score(combat, hero, foe);
        Assert.True(combat.TryPlayCard(hero, TestCards.InHand(hero, TestCards.PreparedBlow), foe));
        combat.EndTurn(hero);
        Assert.True(combat.TryMove(foe, new HexCoord(3, 0)));
        combat.EndTurn(foe);
        Assert.True(effect.Score(combat, hero, foe) < before);
    }

    [Fact]
    public void PreparedStrike_IsWorthMore_AgainstACorneredPrey()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant foe = TestCards.Monster(new HexCoord(1, 0), hp: 60);
        HexMap field = TestCards.OpenField();
        foreach (HexCoord cell in foe.Position.Neighbors().Where(c => c != HexCoord.Zero))
        {
            field[cell] = new HexCell(HexTerrain.Grass, HexFeature.Rock);
        }

        var effect = new PrepareStrikeEffect(10);
        CombatSession combat = TestCards.Start(field, hero, foe);
        Assert.True(combat.IsCornered(foe));
        Assert.True(effect.Score(combat, hero, foe) >= 9);
    }
}
