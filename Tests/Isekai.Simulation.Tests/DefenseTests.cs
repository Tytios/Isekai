using Isekai.Simulation.Combat;
using Isekai.Simulation.Hex;
using Xunit;

namespace Isekai.Simulation.Tests;

public class DefenseTests
{
    private static (CombatSession Combat, Combatant Hero, Combatant Monster) Duel()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant monster = TestCards.Monster(new HexCoord(1, 0));
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, monster);
        combat.EndTurn(hero);
        return (combat, hero, monster);
    }

    [Theory]
    [InlineData(DefenseOutcome.Missed, 27)]
    [InlineData(DefenseOutcome.Parried, 28)]
    [InlineData(DefenseOutcome.Perfect, 30)]
    public void Defense_ReducesTheIncomingBite(DefenseOutcome outcome, int heroHpAfter)
    {
        (CombatSession combat, Combatant hero, Combatant monster) = Duel();

        combat.SetDefense(hero, outcome);
        Assert.True(combat.TryPlayCard(monster, TestCards.InHand(monster, TestCards.Bite), hero));

        // Morsure : 3 dégâts ; parade réussie : moitié arrondie (2 évités sur 3 → 1,5 arrondi à 2 gardés).
        Assert.Equal(heroHpAfter, hero.Hp);
        Assert.Equal(DefenseOutcome.None, hero.PendingDefense);
    }

    [Fact]
    public void Dodge_AvoidsTheWholeCard_AndStepsAway()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant monster = TestCards.Monster(new HexCoord(1, 0), deck: TestCards.Spit);
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, monster);
        var events = TestCards.Record<DodgedEvent>(combat);
        combat.EndTurn(hero);

        combat.SetDefense(hero, DefenseOutcome.Dodged);
        Assert.True(combat.TryPlayCard(monster, TestCards.InHand(monster, TestCards.Spit), hero));

        // Même le crachat, que la parade n'arrête pas, passe à côté.
        Assert.False(hero.Cards.HandContains(TestCards.SpitStatus.Id));
        Assert.Equal(30, hero.Hp);
        Assert.Equal(2, hero.Position.DistanceTo(monster.Position));
        Assert.Equal(hero.Position, Assert.Single(events).Cell);
        Assert.Equal(DefenseOutcome.None, hero.PendingDefense);
    }

    [Fact]
    public void FailedDodge_HurtsMore()
    {
        (CombatSession combat, Combatant hero, Combatant monster) = Duel();
        combat.SetDefense(hero, DefenseOutcome.DodgeFailed);
        combat.TryPlayCard(monster, TestCards.InHand(monster, TestCards.Bite), hero);
        Assert.Equal(25, hero.Hp);
        Assert.Equal(HexCoord.Zero, hero.Position);
    }

    [Fact]
    public void Dodge_NeedsRoom_AndFreeFeet_AndACardThatMissesTheNextCell()
    {
        (CombatSession combat, Combatant hero, Combatant monster) = Duel();
        Assert.NotNull(combat.DodgeCell(monster, hero, TestCards.Bite));

        var sweep = new Cards.CardDefinition { Id = "sweep", Name = "Fauchage", Effects = new Cards.ICardEffect[] { new Cards.AreaDamageEffect(4, Cards.AreaShape.Arc) } };
        Assert.Null(combat.DodgeCell(monster, hero, sweep));

        combat.AddStatusCard(hero, TestCards.SpitStatus, Cards.PileDestination.Hand);
        Assert.Null(combat.DodgeCell(monster, hero, TestCards.Bite));

        // Sans place où aller, le coup porte comme si de rien n'était.
        combat.SetDefense(hero, DefenseOutcome.Dodged);
        combat.TryPlayCard(monster, TestCards.InHand(monster, TestCards.Bite), hero);
        Assert.Equal(27, hero.Hp);
    }

    [Fact]
    public void DodgeWindow_IsTighterThanTheParry()
    {
        var tuning = new DefenseTuning();
        Assert.Equal(DefenseOutcome.Dodged, DefenseTiming.GradeDodge(-0.04, tuning));
        Assert.Equal(DefenseOutcome.DodgeFailed, DefenseTiming.GradeDodge(0.07, tuning));
        Assert.Equal(DefenseOutcome.Parried, DefenseTiming.Grade(0.07, tuning));
    }

    [Fact]
    public void PerfectDefense_CountersTheAttacker()
    {
        (CombatSession combat, Combatant hero, Combatant monster) = Duel();
        var events = TestCards.Record<DefenseResolvedEvent>(combat);

        combat.SetDefense(hero, DefenseOutcome.Perfect);
        combat.TryPlayCard(monster, TestCards.InHand(monster, TestCards.Bite), hero);

        Assert.Equal(12 - new CombatRules().PerfectCounterDamage, monster.Hp);
        DefenseResolvedEvent resolved = Assert.Single(events);
        Assert.Equal(3, resolved.Prevented);
    }

    [Fact]
    public void Defense_IsConsumedByTheFirstHitOnly()
    {
        (CombatSession combat, Combatant hero, Combatant monster) = Duel();

        combat.SetDefense(hero, DefenseOutcome.Perfect);
        combat.DealDamage(monster, hero, 3);
        combat.DealDamage(monster, hero, 3);

        Assert.Equal(27, hero.Hp);
    }

    [Fact]
    public void UnusedDefense_DoesNotCarryOverToALaterAttack()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant monster = TestCards.Monster(new HexCoord(1, 0), deck: TestCards.Spit);
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, monster);
        combat.EndTurn(hero);

        // Réaction prévue, mais la carte ne frappe pas (Crachat impose un statut) : elle disparaît avec la carte.
        combat.SetDefense(hero, DefenseOutcome.Perfect);
        Assert.True(combat.TryPlayCard(monster, TestCards.InHand(monster, TestCards.Spit), hero));
        Assert.Equal(DefenseOutcome.None, hero.PendingDefense);

        combat.DealDamage(monster, hero, 3);
        Assert.Equal(27, hero.Hp);
    }

    [Theory]
    [InlineData(0.0, DefenseOutcome.Perfect)]
    [InlineData(-0.02, DefenseOutcome.Perfect)]
    [InlineData(0.06, DefenseOutcome.Parried)]
    [InlineData(-0.12, DefenseOutcome.Missed)]
    public void Timing_IsGradedAroundTheImpact(double offset, DefenseOutcome expected)
        => Assert.Equal(expected, DefenseTiming.Grade(offset, new DefenseTuning()));

    /// <summary>Un coup lourd laisse plus de temps qu'un coup vif, et l'imprévu empêche de compter dans sa tête.</summary>
    [Fact]
    public void TheRing_DoesNotAlwaysCloseAtTheSamePace()
    {
        Assert.True(ReactionEase.Lead(0.6, 6, 0) > ReactionEase.Lead(0.6, 2, 0));
        Assert.True(ReactionEase.Lead(0.6, 3, 1) - ReactionEase.Lead(0.6, 3, 0) > 0.2);
        Assert.InRange(ReactionEase.Lead(0.6, 12, 1), 0.6, 1.2);
    }

    [Fact]
    public void NoPress_IsAMiss_AndTheWindowCloses()
    {
        var tuning = new DefenseTuning();
        Assert.Equal(DefenseOutcome.Missed, DefenseTiming.Grade(null, tuning));
        Assert.False(DefenseTiming.IsClosed(0.05, tuning));
        Assert.True(DefenseTiming.IsClosed(0.2, tuning));
    }

    /// <summary>La difficulté se voit à la largeur de la bande : elle doit donc vraiment changer la fenêtre.</summary>
    [Fact]
    public void Ease_WidensOrNarrowsTheWindows()
    {
        Assert.True(ReactionEase.Parry(-3, 3) > ReactionEase.Parry(0, 3));
        Assert.True(ReactionEase.Parry(0, 3) > ReactionEase.Parry(4, 3));
        Assert.True(ReactionEase.Parry(0, 6) > ReactionEase.Parry(0, 2));
        Assert.True(ReactionEase.Combo(2) > ReactionEase.Combo(4));
        Assert.Equal(ReactionEase.Hardest, ReactionEase.Parry(50, 1));
        var tuning = new DefenseTuning { ParryWindow = 0.2, PerfectWindow = 0.05 };
        Assert.Equal(DefenseOutcome.Parried, DefenseTiming.Grade(0.18, tuning));
        Assert.Equal(DefenseOutcome.Missed, DefenseTiming.Grade(0.18, tuning.Eased(0.8)));
        Assert.Equal(DefenseOutcome.Parried, DefenseTiming.Grade(0.28, tuning.Eased(1.5)));
    }

    /// <summary>Frapper sans être vu : 20 % de plus, au premier tour seulement, et jamais moins d'un point.</summary>
    [Fact]
    public void FromShadow_HitsHarderDuringTheFirstRoundOnly()
    {
        var hero = new Combatant(0, "Héros", "hero", Team.Players, 1, 30, 8, HexCoord.Zero, new[] { TestCards.Bite }, new Isekai.Simulation.Common.SeededRandom(1)) { FromShadow = true };
        Combatant monster = TestCards.Monster(new HexCoord(1, 0));
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, monster);
        Assert.Equal(12, combat.PreviewDamage(hero, monster, 10));
        Assert.Equal(4, combat.PreviewDamage(hero, monster, 3));
        Assert.Equal(12, combat.CreatePreview().PreviewDamage(hero, monster, 10));
        combat.EndTurn(hero);
        combat.EndTurn(monster);
        Assert.Equal(2, combat.Round);
        Assert.Equal(10, combat.PreviewDamage(hero, monster, 10));
    }

    [Fact]
    public void HoldGauge_FiresOnce_AndNeedsARelease()
    {
        var gauge = new Isekai.Simulation.Feel.HoldGauge();
        Assert.False(gauge.Tick(true, "fleur", 0.5f, 0.3f));
        Assert.InRange(gauge.Level, 0.59f, 0.61f);
        Assert.True(gauge.Tick(true, "fleur", 0.5f, 0.3f));
        Assert.False(gauge.Tick(true, "fleur", 0.5f, 5f));
        gauge.Tick(false, "fleur", 0.5f, 0.1f);
        gauge.Tick(true, "fleur", 0.5f, 0.4f);
        // Changer de cible repart de zéro.
        Assert.False(gauge.Tick(true, "loup", 0.5f, 0.3f));
        gauge.Spend();
        Assert.False(gauge.Tick(true, "loup", 0.5f, 5f));
    }
}
