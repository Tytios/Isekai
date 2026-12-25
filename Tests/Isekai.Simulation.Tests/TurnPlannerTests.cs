using System.Linq;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Xunit;

namespace Isekai.Simulation.Tests;

public class TurnPlannerTests
{
    [Fact]
    public void Planning_DoesNotTouchTheRealCombat_ButPreviewsTheResult()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero, TestCards.Strike, TestCards.Strike, TestCards.Parry);
        Combatant monster = TestCards.Monster(new HexCoord(3, 0));
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, monster);
        var planner = new TurnPlanner(combat, hero);

        Assert.True(planner.TryAddMove(new HexCoord(2, 0)));
        Assert.True(planner.TryAddCard(TestCards.InHand(hero, TestCards.Strike), monster));

        // Le vrai combat n'a pas bougé…
        Assert.Equal(HexCoord.Zero, hero.Position);
        Assert.Equal(10, hero.DecisionPoints);
        Assert.Equal(12, monster.Hp);
        Assert.Equal(3, hero.Cards.Hand.Count);

        // … mais l'aperçu montre le fantôme et les dégâts exacts.
        Assert.Equal(new HexCoord(2, 0), planner.Ghost.Position);
        Assert.Equal(5, planner.Ghost.DecisionPoints);
        Assert.Equal(8, planner.Project(monster).Hp);
        Assert.Equal(5, planner.TotalCost);
    }

    [Fact]
    public void Actions_StartFromTheGhostPosition()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant monster = TestCards.Monster(new HexCoord(3, 0));
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, monster);
        var planner = new TurnPlanner(combat, hero);

        // Hors de portée depuis la vraie position, à portée depuis le fantôme.
        Assert.False(planner.TryAddCard(TestCards.InHand(hero, TestCards.Strike), monster));
        Assert.True(planner.TryAddMove(new HexCoord(2, 0)));
        Assert.True(planner.TryAddCard(TestCards.InHand(hero, TestCards.Strike), monster));
    }

    [Fact]
    public void QueuedCard_LeavesTheGhostHand_AndPointsRunOut()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero, TestCards.Strike, TestCards.Strike, TestCards.Strike);
        Combatant monster = TestCards.Monster(new HexCoord(1, 0), hp: 40);
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, monster);
        var planner = new TurnPlanner(combat, hero);
        var strikes = hero.Cards.Hand.ToList();

        Assert.True(planner.TryAddCard(strikes[0], monster));
        Assert.False(planner.TryAddCard(strikes[0], monster)); // déjà dans la file
        Assert.True(planner.TryAddCard(strikes[1], monster));
        Assert.False(planner.TryAddCard(strikes[2], monster)); // 2 PD restants pour 4
        Assert.Equal(2, planner.Ghost.DecisionPoints);
    }

    [Fact]
    public void RemovingAMove_DropsTheActionsThatNeededIt()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant monster = TestCards.Monster(new HexCoord(3, 0));
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, monster);
        var planner = new TurnPlanner(combat, hero);
        planner.TryAddMove(new HexCoord(2, 0));
        planner.TryAddCard(TestCards.InHand(hero, TestCards.Strike), monster);

        planner.RemoveAt(0);

        Assert.True(planner.IsEmpty);
        Assert.Equal(HexCoord.Zero, planner.Ghost.Position);
        Assert.Equal(12, planner.Project(monster).Hp);
    }

    [Fact]
    public void RemovingAnAction_RecomputesTheFollowingCosts()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant monster = TestCards.Monster(new HexCoord(-4, 0));
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, monster);
        var planner = new TurnPlanner(combat, hero);

        // Un pas (1 PD, un pas gardé), puis un autre pas (gratuit grâce au pas gardé).
        planner.TryAddMove(new HexCoord(1, 0));
        planner.TryAddMove(new HexCoord(2, 0));
        Assert.Equal(new[] { 1, 0 }, planner.Actions.Select(a => a.Cost));

        planner.RemoveAt(0);

        // Depuis le départ, aller en (2, 0) fait 2 pas : 1 PD.
        PlannedMove move = Assert.IsType<PlannedMove>(Assert.Single(planner.Actions));
        Assert.Equal(1, move.Cost);
        Assert.Equal(2, move.Path.Count);
    }

    [Fact]
    public void Execute_PlaysTheQueueOnTheRealCombat_ThenEndsTheTurn()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant monster = TestCards.Monster(new HexCoord(3, 0));
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, monster);
        var planner = new TurnPlanner(combat, hero);
        planner.TryAddMove(new HexCoord(2, 0));
        planner.TryAddCard(TestCards.InHand(hero, TestCards.Strike), monster);

        Assert.Equal(2, planner.Execute());

        Assert.Equal(new HexCoord(2, 0), hero.Position);
        Assert.Equal(8, monster.Hp);
        Assert.Same(monster, combat.Current);
        Assert.Single(combat.CardUses);
    }

    [Fact]
    public void KillingBlow_IsPreviewed_WithoutEndingTheRealCombat()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant monster = TestCards.Monster(new HexCoord(1, 0), hp: 3);
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, monster);
        var planner = new TurnPlanner(combat, hero);

        Assert.True(planner.TryAddCard(TestCards.InHand(hero, TestCards.Strike), monster));

        Assert.False(planner.Project(monster).IsAlive);
        Assert.True(planner.TurnEnds);
        Assert.False(combat.IsOver);
        Assert.True(monster.IsAlive);
    }

    [Fact]
    public void CardThatEndsTheTurn_ClosesTheQueue_WithoutRevealingTheNextTurn()
    {
        var lastWord = new Cards.CardDefinition { Id = "last_word", Name = "Dernier mot", Cost = 6, EndsTurn = true, Effects = new Cards.ICardEffect[] { new Cards.DamageEffect(2) } };
        Combatant hero = TestCards.Hero(HexCoord.Zero, lastWord, TestCards.Strike, TestCards.Strike);
        Combatant monster = TestCards.Monster(new HexCoord(1, 0));
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, monster);
        var planner = new TurnPlanner(combat, hero);

        Assert.True(planner.TryAddCard(TestCards.InHand(hero, lastWord), monster));

        Assert.True(planner.TurnEnds);
        Assert.False(planner.TryAddMove(new HexCoord(-1, 0)));
        // L'aperçu n'a pas fait commencer le tour du monstre.
        Assert.Same(planner.Ghost, planner.Projected.Current);
    }

    [Fact]
    public void Flee_IsPlannedFromAnExitCell()
    {
        Combatant hero = TestCards.Hero(new HexCoord(4, 0));
        Combatant monster = TestCards.Monster(new HexCoord(-3, 0));
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, monster);
        var planner = new TurnPlanner(combat, hero);

        Assert.False(planner.TryAddFlee());
        Assert.True(planner.TryAddMove(new HexCoord(5, 0)));
        Assert.True(planner.TryAddFlee());
        Assert.True(planner.TurnEnds);
        Assert.False(hero.IsFleeing);
    }

    [Fact]
    public void Reordering_PlaysTheActionsInTheNewOrder()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant monster = TestCards.Monster(new HexCoord(1, 0));
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, monster);
        var planner = new TurnPlanner(combat, hero);
        planner.TryAddCard(TestCards.InHand(hero, TestCards.Strike), monster);
        planner.TryAddCard(TestCards.InHand(hero, TestCards.Parry), null);
        planner.TryAddMove(new HexCoord(0, 1));

        Assert.Null(planner.Reorder(2, 0));

        Assert.Equal(new HexCoord(0, 1), Assert.IsType<PlannedMove>(planner.Actions[0]).Destination);
        Assert.Equal(TestCards.Strike, Assert.IsType<PlannedCard>(planner.Actions[1]).Card.Definition);
        Assert.Equal(3, planner.Execute());
        Assert.Equal(8, monster.Hp);
    }

    [Fact]
    public void Reordering_IsRefused_WhenAnActionNoLongerHolds()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant monster = TestCards.Monster(new HexCoord(3, 0));
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, monster);
        var planner = new TurnPlanner(combat, hero);
        planner.TryAddMove(new HexCoord(2, 0));
        planner.TryAddCard(TestCards.InHand(hero, TestCards.Strike), monster);

        // Frapper avant d'avancer : l'ennemi est trop loin. La file reste intacte, et on sait pourquoi.
        PlannedAction? blocked = planner.Reorder(0, 1);

        Assert.Equal(TestCards.Strike, Assert.IsType<PlannedCard>(blocked).Card.Definition);
        Assert.IsType<PlannedMove>(planner.Actions[0]);
        Assert.IsType<PlannedCard>(planner.Actions[1]);
        Assert.Equal(8, planner.Project(monster).Hp);
    }

    [Fact]
    public void Reordering_CanCompleteACombo()
    {
        var combo = new ComboDefinition { Id = "riposte", Name = "Riposte", Sequence = new[] { "parry", "strike" }, Damage = 2, PerfectDamage = 4 };
        var hero = new Combatant(1, "Héros", "hero", Team.Players, 1, 30, 10, HexCoord.Zero, new[] { TestCards.Strike, TestCards.Parry }, new SeededRandom(1)) { Combos = new[] { combo } };
        Combatant monster = TestCards.Monster(new HexCoord(1, 0));
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, monster);
        var planner = new TurnPlanner(combat, hero);
        planner.TryAddCard(TestCards.InHand(hero, TestCards.Strike), monster);
        planner.TryAddCard(TestCards.InHand(hero, TestCards.Parry), null);
        Assert.DoesNotContain(planner.Actions, a => a is PlannedCard { Combo: not null });

        Assert.Null(planner.Reorder(1, 0));

        Assert.Equal(combo, Assert.IsType<PlannedCard>(planner.Actions[1]).Combo);
    }
}
