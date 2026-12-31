using System.Linq;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Progression;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>Le coup appuyé (§7.11 bis) et les pouvoirs gagnés tous les cinq niveaux (§6.2 bis).</summary>
public class PowerTests
{
    private static readonly CardDefinition Jab = new() { Id = "jab", Name = "Pointe", Cost = 3, Effects = new ICardEffect[] { new DamageEffect(4) } };

    private static (CombatSession Combat, Combatant Hero, Combatant Near, Combatant Behind) Fight(HeroPower powers = HeroPower.None, int hp = 30)
    {
        Combatant hero = Hero(powers);
        Combatant near = TestCards.Monster(new HexCoord(1, 0), hp: hp);
        Combatant behind = TestCards.Monster(new HexCoord(2, 0), hp: 30);
        return (TestCards.Start(TestCards.OpenField(), hero, near, behind), hero, near, behind);
    }

    private static Combatant Hero(HeroPower powers)
        => new(1, "Héros", "hero", Team.Players, 1, 30, 10, HexCoord.Zero, new[] { Jab, Jab, Jab, Jab }, new SeededRandom(1)) { Perks = new Perks { Powers = powers } };

    private static void Play(CombatSession combat, Combatant hero, Combatant target, bool press = false)
        => Assert.True(combat.TryPlayCard(hero, TestCards.InHand(hero, Jab), target, press));

    [Theory]
    [InlineData(ComboOutcome.Missed, 0)]
    [InlineData(ComboOutcome.Hit, 2)]
    [InlineData(ComboOutcome.Perfect, 3)]
    public void Press_AddsToTheBlow_AndMissingCostsNothing(ComboOutcome outcome, int more)
    {
        (CombatSession combat, Combatant hero, Combatant near, _) = Fight();

        Play(combat, hero, near, press: true);
        Assert.True(hero.PendingCombo?.Combo.IsPress);
        combat.ResolveCombo(hero, outcome);

        Assert.Equal(30 - 4 - more, near.Hp);
    }

    [Fact]
    public void Press_ComesOncePerTurn()
    {
        (CombatSession combat, Combatant hero, Combatant near, _) = Fight();
        Play(combat, hero, near, press: true);
        combat.ResolveCombo(hero, ComboOutcome.Hit);

        Play(combat, hero, near, press: true);

        Assert.Null(hero.PendingCombo);
    }

    /// <summary>La file ne propose l'anneau que sur la dernière attaque, même si une autre action la suit.</summary>
    [Fact]
    public void Planner_PressesTheLastAttackOnly()
    {
        (CombatSession combat, Combatant hero, Combatant near, _) = Fight();
        var plan = new TurnPlanner(combat, hero);
        Assert.True(plan.TryAddCard(hero.Cards.Hand[0], near));
        Assert.True(plan.TryAddCard(hero.Cards.Hand[1], near));

        near.IsShaken = true;
        plan.ExecuteNext();
        Assert.Null(hero.PendingCombo);
        plan.ExecuteNext();
        Assert.True(hero.PendingCombo?.Combo.IsPress);
    }

    /// <summary>Un coup ordinaire part tout seul ; il faut avoir paré juste avant, et l'ouverture ne dure qu'un tour.</summary>
    [Fact]
    public void Press_NeedsAnOpening()
    {
        (CombatSession combat, Combatant hero, Combatant near, Combatant behind) = Fight();
        void Turn(bool parry)
        {
            var plan = new TurnPlanner(combat, hero);
            Assert.True(plan.TryAddCard(hero.Cards.Hand[0], near));
            plan.ExecuteNext();
            Assert.Equal(parry, hero.PendingCombo is not null);
            plan.Finish();
            Assert.False(hero.HasOpening);
        }

        void Foes(DefenseOutcome outcome)
        {
            combat.SetDefense(hero, outcome);
            combat.DealDamage(near, hero, 2);
            combat.EndTurn(near);
            combat.EndTurn(behind);
        }

        Turn(parry: false);
        Foes(DefenseOutcome.Parried);
        Turn(parry: true);
        Foes(DefenseOutcome.Missed);
        Turn(parry: false);
    }

    /// <summary>La garde tient jusqu'à son prochain tour, pas au-delà ; frapper ne met pas en garde.</summary>
    [Fact]
    public void Guard_LastsUntilTheNextTurn()
    {
        var guard = new CardDefinition { Id = "guard", Name = "Garde", Cost = 3, Targeting = CardTargeting.Self, Effects = new ICardEffect[] { new BlockEffect(5) } };
        Assert.True(guard.IsGuard);
        Assert.False(Jab.IsGuard);
        var hero = new Combatant(1, "Héros", "hero", Team.Players, 1, 30, 10, HexCoord.Zero, new[] { Jab, guard, guard, guard }, new SeededRandom(1));
        Combatant near = TestCards.Monster(new HexCoord(1, 0), hp: 30);
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, near);
        Play(combat, hero, near);
        Assert.False(hero.OnGuard);
        Assert.True(combat.TryPlayCard(hero, TestCards.InHand(hero, guard), null));
        Assert.True(hero.OnGuard);
        combat.EndTurn(hero);
        Assert.True(hero.OnGuard);
        combat.EndTurn(near);
        Assert.False(hero.OnGuard);
    }

    /// <summary>Le geste voyage : l'autre écran ouvre le même coup appuyé.</summary>
    [Fact]
    public void Press_IsPartOfTheStep()
    {
        (CombatSession combat, Combatant hero, Combatant near, _) = Fight();
        Assert.True(combat.Apply(CombatSession.StepOf(hero, TestCards.InHand(hero, Jab), near) with { Press = true }));
        Assert.True(hero.PendingCombo?.Combo.IsPress);
    }

    [Fact]
    public void HeavyPress_AddsHalfTheBonus()
    {
        (CombatSession combat, Combatant hero, Combatant near, _) = Fight(HeroPower.HeavyPress);
        Play(combat, hero, near, press: true);
        combat.ResolveCombo(hero, ComboOutcome.Hit);
        Assert.Equal(30 - 4 - 3, near.Hp);
    }

    [Fact]
    public void QuickStart_IsForOneAttackATurn_AndNeverFree()
    {
        (CombatSession combat, Combatant hero, Combatant near, _) = Fight(HeroPower.QuickStart);
        int points = hero.DecisionPoints;
        Play(combat, hero, near);
        Assert.Equal(points - 2, hero.DecisionPoints);
        Play(combat, hero, near);
        Assert.Equal(points - 5, hero.DecisionPoints);
    }

    [Fact]
    public void Pierce_ReachesTheOneBehind()
    {
        (CombatSession combat, Combatant hero, Combatant near, Combatant behind) = Fight(HeroPower.Pierce);
        Play(combat, hero, near);
        Assert.Equal(26, near.Hp);
        Assert.Equal(28, behind.Hp);
    }

    [Fact]
    public void ThirdBlow_StrikesAgain_HalfAsHard()
    {
        (CombatSession combat, Combatant hero, Combatant near, _) = Fight(HeroPower.ThirdBlow);
        Play(combat, hero, near);
        Play(combat, hero, near);
        Assert.Equal(22, near.Hp);
        Play(combat, hero, near);
        Assert.Equal(16, near.Hp);
    }

    /// <summary>Abattu par le coup appuyé plutôt que par la carte : cela compte autant.</summary>
    [Fact]
    public void Feast_HealsOnAnyKill()
    {
        (CombatSession combat, Combatant hero, Combatant near, _) = Fight(HeroPower.Feast, hp: 6);
        combat.DealDamage(near, hero, 8);
        int hurt = hero.Hp;
        Play(combat, hero, near, press: true);
        combat.ResolveCombo(hero, ComboOutcome.Hit);
        Assert.False(near.IsAlive);
        Assert.Equal(hurt + HeroPowers.FeastHeal, hero.Hp);
    }

    [Fact]
    public void PerfectParry_GivesPointsOnce_AndHurtsAround()
    {
        (CombatSession combat, Combatant hero, Combatant near, Combatant behind) = Fight(HeroPower.ParryPoints | HeroPower.Shockwave);
        combat.EndTurn(hero);
        for (int i = 0; i < 2; i++)
        {
            combat.SetDefense(hero, DefenseOutcome.Perfect);
            combat.DealDamage(near, hero, 5);
        }

        Assert.Equal(HeroPowers.ParryPoints, hero.CarriedDecisionPoints);
        Assert.Equal(30 - (2 * (HeroPowers.ShockwaveDamage + combat.Rules.PerfectCounterDamage)), near.Hp);
        Assert.Equal(30, behind.Hp);
    }

    [Fact]
    public void Offers_OneTrioPerStep_ThenWhatWasLeft()
    {
        Assert.Empty(HeroPowers.Offered(4, HeroPower.None));
        Assert.Equal(HeroPowers.All.Take(3), HeroPowers.Offered(5, HeroPower.None));
        Assert.Empty(HeroPowers.Offered(9, HeroPower.Pierce));
        Assert.Equal(HeroPowers.All.Skip(3).Take(3), HeroPowers.Offered(10, HeroPower.Pierce));
        Assert.Equal(new[] { HeroPower.QuickStart, HeroPower.ParryPoints, HeroPower.HeavyPress },
            HeroPowers.Offered(20, HeroPower.Pierce | HeroPower.Feast | HeroPower.Shockwave));
    }

    [Fact]
    public void Powers_AreSaved_AndCanBeTakenBack()
    {
        var rules = new ProgressionRules();
        var hero = new HeroProgress(rules, 5, new[] { "jab" }, new[] { "jab" });
        Assert.False(hero.TakePower(HeroPower.Feast));
        Assert.True(hero.TakePower(HeroPower.Pierce));
        Assert.Empty(hero.OfferedPowers);

        HeroProgress again = HeroProgress.FromSave(rules, new Saves.HeroSave { Level = 5, Powers = hero.Powers });
        Assert.Equal(HeroPower.Pierce, again.Powers);
        again.ForgetSkills();
        Assert.Equal(3, again.OfferedPowers.Count);
    }
}
