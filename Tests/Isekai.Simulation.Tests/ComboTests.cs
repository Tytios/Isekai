using System.Linq;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Saves;
using Xunit;

namespace Isekai.Simulation.Tests;

public class ComboTests
{
    private static readonly CardDefinition Backhand = new()
    {
        Id = "backhand", Name = "Revers", Cost = 4, Effects = new ICardEffect[] { new DamageEffect(4) },
    };

    private static readonly ComboDefinition FinalCut = new()
    {
        Id = "final_cut", Name = "Taille finale", Sequence = new[] { "strike", "backhand" }, Damage = 3, PerfectDamage = 5,
    };

    // Le héros au contact d'un monstre de 12 PV, qui connaît « Taille finale ».
    private static (CombatSession Combat, Combatant Hero, Combatant Monster) Duel(params ComboDefinition[] combos)
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero, TestCards.Strike, Backhand, TestCards.Parry);
        hero.Combos = combos.Length == 0 ? new[] { FinalCut } : combos;
        Combatant monster = TestCards.Monster(new HexCoord(1, 0));
        return (TestCards.Start(TestCards.OpenField(), hero, monster), hero, monster);
    }

    private static void Play(CombatSession combat, Combatant hero, CardDefinition card, Combatant? target)
        => Assert.True(combat.TryPlayCard(hero, TestCards.InHand(hero, card), target));

    [Fact]
    public void Sequence_OnTheSameTarget_TriggersTheCombo()
    {
        (CombatSession combat, Combatant hero, Combatant monster) = Duel();
        var triggered = TestCards.Record<ComboTriggeredEvent>(combat);

        Play(combat, hero, TestCards.Strike, monster);
        Assert.Null(hero.PendingCombo);
        Play(combat, hero, Backhand, monster);

        Assert.Equal(FinalCut, hero.PendingCombo?.Combo);
        Assert.Equal(monster, hero.PendingCombo?.Target);
        Assert.Single(triggered);
    }

    /// <summary>Une carte qui a pris une de ses deux voies reste le même geste pour les enchaînements.</summary>
    [Fact]
    public void ChosenVersion_StillCountsInTheCombo()
    {
        var wide = new CardDefinition { Id = "strike_a", Origin = "strike", Name = "Taille large", Cost = 4, Effects = new ICardEffect[] { new DamageEffect(4) } };
        Combatant hero = TestCards.Hero(HexCoord.Zero, wide, Backhand, TestCards.Parry);
        hero.Combos = new[] { FinalCut };
        Combatant monster = TestCards.Monster(new HexCoord(1, 0));
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, monster);

        Play(combat, hero, wide, monster);
        Play(combat, hero, Backhand, monster);

        Assert.Equal(FinalCut, hero.PendingCombo?.Combo);
    }

    [Fact]
    public void WrongOrder_DoesNotTrigger()
    {
        (CombatSession combat, Combatant hero, Combatant monster) = Duel();

        Play(combat, hero, Backhand, monster);
        Play(combat, hero, TestCards.Strike, monster);

        Assert.Null(hero.PendingCombo);
    }

    [Theory]
    [InlineData(ComboOutcome.Missed, 4)]
    [InlineData(ComboOutcome.Hit, 1)]
    public void Resolve_DealsTheBonusStrike(ComboOutcome outcome, int monsterHpAfter)
    {
        (CombatSession combat, Combatant hero, Combatant monster) = Duel();
        Play(combat, hero, TestCards.Strike, monster);
        Play(combat, hero, Backhand, monster);

        Assert.True(combat.ResolveCombo(hero, outcome));

        // 12 PV - 4 - 4 = 4 ; un raté ne fait perdre que le bonus.
        Assert.Equal(monsterHpAfter, monster.Hp);
        Assert.Null(hero.PendingCombo);
    }

    [Fact]
    public void PerfectResolve_HitsHarder()
    {
        (CombatSession combat, Combatant hero, Combatant monster) = Duel();
        Play(combat, hero, TestCards.Strike, monster);
        Play(combat, hero, Backhand, monster);

        combat.ResolveCombo(hero, ComboOutcome.Perfect);

        Assert.False(monster.IsAlive);
        Assert.True(combat.IsOver);
    }

    [Fact]
    public void UnresolvedCombo_IsLostOnTheNextAction()
    {
        (CombatSession combat, Combatant hero, Combatant monster) = Duel();
        Play(combat, hero, TestCards.Strike, monster);
        Play(combat, hero, Backhand, monster);

        Assert.True(combat.TryMove(hero, new HexCoord(0, 1)));

        Assert.Null(hero.PendingCombo);
        Assert.False(combat.ResolveCombo(hero, ComboOutcome.Perfect));
        Assert.Equal(4, monster.Hp);
    }

    [Fact]
    public void SelfCard_KeepsTheChain_AndMovesDoNotBreakIt()
    {
        var guardCut = new ComboDefinition { Id = "guard_cut", Name = "Garde et taille", Sequence = new[] { "strike", "parry", "backhand" }, Damage = 2 };
        (CombatSession combat, Combatant hero, Combatant monster) = Duel(FinalCut, guardCut);
        hero.DecisionPoints = 20;

        Play(combat, hero, TestCards.Strike, monster);
        Play(combat, hero, TestCards.Parry, null);
        Assert.True(combat.TryMove(hero, new HexCoord(1, -1)));
        Play(combat, hero, Backhand, monster);

        Assert.Equal(guardCut, hero.PendingCombo?.Combo);
    }

    [Fact]
    public void AnotherTarget_RestartsTheChain()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero, TestCards.Strike, Backhand);
        hero.Combos = new[] { FinalCut };
        Combatant first = TestCards.Monster(new HexCoord(1, 0));
        Combatant second = new(3, "Autre", "monster", Team.Monsters, 1, 12, 10, new HexCoord(-1, 0), new[] { TestCards.Bite }, new SeededRandom(3), new AiProfile());
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, first, second);

        Play(combat, hero, TestCards.Strike, first);
        Play(combat, hero, Backhand, second);

        Assert.Null(hero.PendingCombo);
    }

    [Fact]
    public void ChainDoesNotCarryOverToTheNextTurn()
    {
        (CombatSession combat, Combatant hero, Combatant monster) = Duel();
        Play(combat, hero, TestCards.Strike, monster);
        combat.EndTurn(hero);

        Assert.Empty(hero.ComboChain);
    }

    [Fact]
    public void Planner_MarksTheComboInTheQueue_AndStepwiseExecutionLetsItResolve()
    {
        (CombatSession combat, Combatant hero, Combatant monster) = Duel();
        var planner = new TurnPlanner(combat, hero);

        Assert.True(planner.TryAddCard(TestCards.InHand(hero, TestCards.Strike), monster));
        Assert.True(planner.TryAddCard(TestCards.InHand(hero, Backhand), monster));
        var cards = planner.Actions.OfType<PlannedCard>().ToList();
        Assert.Null(cards[0].Combo);
        Assert.Equal(FinalCut, cards[1].Combo);

        // L'aperçu ne compte pas le bonus : il dépend du QTE.
        Assert.Equal(4, planner.Project(monster).Hp);

        Assert.True(planner.ExecuteNext());
        Assert.True(planner.ExecuteNext());
        Assert.True(combat.ResolveCombo(hero, ComboOutcome.Hit));
        Assert.False(planner.ExecuteNext());
        planner.Finish();

        Assert.Equal(1, monster.Hp);
        Assert.NotEqual(hero, combat.Current);
    }

    [Fact]
    public void Execute_WithoutQte_LosesTheCombo()
    {
        (CombatSession combat, Combatant hero, Combatant monster) = Duel();
        var planner = new TurnPlanner(combat, hero);
        planner.TryAddCard(TestCards.InHand(hero, TestCards.Strike), monster);
        planner.TryAddCard(TestCards.InHand(hero, Backhand), monster);

        Assert.Equal(2, planner.Execute());

        Assert.Equal(4, monster.Hp);
        Assert.Null(hero.PendingCombo);
    }

    [Theory]
    [InlineData("", 0, 0, true)]
    [InlineData("backhand", 3, 2, false)]
    [InlineData("backhand", 3, 3, true)]
    [InlineData("plunging", 1, 0, false)]
    [InlineData("plunging", 1, 1, true)]
    public void Unlock_DependsOnTheCardLevel(string cardId, int level, int ownedLevel, bool unlocked)
    {
        var combo = new ComboDefinition { Id = "c", Name = "C", Sequence = new[] { "a" }, UnlockCardId = cardId, UnlockLevel = level };

        Assert.Equal(unlocked, combo.IsUnlocked(_ => ownedLevel));
    }

    [Fact]
    public void Match_PrefersTheLongestSequence()
    {
        var shortOne = new ComboDefinition { Id = "s", Name = "S", Sequence = new[] { "b", "c" } };
        var longOne = new ComboDefinition { Id = "l", Name = "L", Sequence = new[] { "a", "b", "c" } };

        Assert.Equal(longOne, ComboDefinition.Match(new[] { shortOne, longOne }, new[] { "a", "b", "c" }));
        Assert.Equal(shortOne, ComboDefinition.Match(new[] { shortOne, longOne }, new[] { "x", "b", "c" }));
    }

    [Theory]
    [InlineData(0.0, ComboOutcome.Perfect)]
    [InlineData(0.1, ComboOutcome.Hit)]
    [InlineData(-0.3, ComboOutcome.Missed)]
    public void Timing_UsesTheDefenseWindows(double offset, ComboOutcome expected)
        => Assert.Equal(expected, ComboTiming.Grade(offset, new DefenseTuning(), wide: false));

    [Fact]
    public void DiscoveredCombos_AreSaved_AndCardLevelIsZeroForMissingCards()
    {
        var progress = new HeroProgress(new ProgressionRules(), 1, new[] { "strike" }, new[] { "strike" });
        Assert.True(progress.DiscoverCombo("hidden"));
        Assert.False(progress.DiscoverCombo("hidden"));

        HeroProgress restored = SaveCodec.Restore(new ProgressionRules(), SaveCodec.Capture(progress, 30, 100, HexCoord.Zero));

        Assert.Contains("hidden", restored.DiscoveredCombos);
        Assert.Equal(1, restored.CardLevel("strike"));
        Assert.Equal(0, restored.CardLevel("absent"));
    }
}
