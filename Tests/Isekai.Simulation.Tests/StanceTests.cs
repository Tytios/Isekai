using System.Linq;
using Isekai.Simulation.AI;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>La garde et le coup préparé, au choix à chaque tour (31/12/2026).</summary>
public class StanceTests
{
    private static CardDefinition Guard(params ICardEffect[] more) => new()
    {
        Id = "guard", Name = "Garde", Kind = CardKind.Skill, Targeting = CardTargeting.Self, Cost = 3, IsStance = true, Effects = more.Prepend(new BlockEffect(5)).ToArray(),
    };

    private static CardDefinition Waiting(int push = 0, int daze = 0) => new()
    {
        Id = "waiting", Name = "Coup préparé", Targeting = CardTargeting.Self, Cost = 4, IsStance = true, Effects = new ICardEffect[] { new LyingInWaitEffect(3, 1, push, daze) },
    };

    private static CombatSession Duel(CardDefinition[] mine, CardDefinition[] theirs, int apart = 1, AiProfile? ai = null)
    {
        var random = new SeededRandom(5);
        var hero = new Combatant(1, "Héros", "hero", Team.Players, 1, 30, 10, HexCoord.Zero, mine, random);
        var foe = new Combatant(2, "Bandit", "bandit", Team.Monsters, 1, 30, 10, new HexCoord(apart, 0), theirs, random, ai);
        var session = new CombatSession(TestCards.OpenField(), new[] { hero, foe }, new CombatRules(), random);
        session.Start();
        return session;
    }

    private static CardInstance Stance(Combatant who, string id) => who.Cards.Stances.First(c => c.Definition.Id == id);

    [Fact]
    public void Stances_AreNeverDrawn_AndAlwaysThere_OncePerTurn()
    {
        CombatSession session = Duel(new[] { TestCards.Strike, Guard(), Waiting() }, new[] { TestCards.Bite }, apart: 4);
        (Combatant hero, Combatant foe) = (session.Combatants[0], session.Combatants[1]);
        Assert.Equal("strike", Assert.Single(hero.Cards.Hand).Definition.Id);
        Assert.Equal(2, hero.Cards.ReadyStances.Count());

        CardInstance guard = Stance(hero, "guard");
        Assert.True(session.TryPlayCard(hero, guard, null));
        Assert.True(hero.OnGuard);
        Assert.False(session.CanPlay(hero, guard));
        Assert.False(session.TryPlayCard(hero, guard, null));
        // Les deux ensemble, si l'on en a les moyens.
        Assert.True(session.TryPlayCard(hero, Stance(hero, "waiting"), null));
        Assert.Equal(3, hero.DecisionPoints);
        Assert.Empty(hero.Cards.Discard);

        session.EndTurn(hero);
        session.EndTurn(foe);
        Assert.True(session.CanPlay(hero, guard));
        // Le coup préparé attend toujours : pas deux à la fois.
        Assert.False(session.CanPlay(hero, Stance(hero, "waiting")));
    }

    [Fact]
    public void AStance_TravelsOverTheNetwork_AndInAStep()
    {
        CombatSession session = Duel(new[] { TestCards.Strike, Guard() }, new[] { TestCards.Bite }, apart: 4);
        Combatant hero = session.Combatants[0];
        CardStep step = CombatSession.StepOf(hero, Stance(hero, "guard"), null);
        Assert.True(step.Belt);
        Assert.Same(Stance(hero, "guard"), CombatSession.CardOf(hero, step));
        int before = session.Digest();
        Assert.True(session.TryPlayCard(hero, Stance(hero, "guard"), null));
        Assert.NotEqual(before, session.Digest());
    }

    [Fact]
    public void SwappingWeapons_BringsItsOwnStances()
    {
        CombatSession session = Duel(new[] { TestCards.Strike, Guard() }, new[] { TestCards.Bite }, apart: 4);
        Combatant hero = session.Combatants[0];
        hero.Reserve = new WeaponSet("Bâton", new CardPiles(new[] { TestCards.Strike, Waiting(push: 2) }, new SeededRandom(3)));
        Assert.True(session.TryPlayCard(hero, Stance(hero, "guard"), null));
        Assert.True(session.TrySwapWeapon(hero));
        Assert.Equal("waiting", Assert.Single(hero.Cards.ReadyStances).Definition.Id);
        Assert.Empty(hero.Reserve!.Cards.ReadyStances);
    }

    [Fact]
    public void AStoppedBlow_IsPaidFor_Once()
    {
        CombatSession session = Duel(new[] { Guard(new RiposteEffect(3, 1)) }, new[] { TestCards.Bite, TestCards.Bite });
        (Combatant hero, Combatant foe) = (session.Combatants[0], session.Combatants[1]);
        Assert.True(session.TryPlayCard(hero, Stance(hero, "guard"), null));
        session.EndTurn(hero);
        Assert.True(session.TryPlayCard(foe, foe.Cards.Hand[0], hero));
        Assert.Equal(30, hero.Hp);
        Assert.Equal(27, foe.Hp);
        Assert.Equal(2, foe.Position.DistanceTo(hero.Position));

        Assert.True(session.TryMove(foe, new HexCoord(1, 0)));
        Assert.True(session.TryPlayCard(foe, foe.Cards.Hand[0], hero));
        Assert.True(hero.Hp < 30);
        Assert.Equal(27, foe.Hp);
    }

    [Fact]
    public void ABlowThatHurts_IsNotPaidFor()
    {
        CombatSession session = Duel(new[] { Guard(new RiposteEffect(3)) }, new[] { new CardDefinition { Id = "big", Name = "Massue", Cost = 4, Effects = new ICardEffect[] { new DamageEffect(12) } } });
        (Combatant hero, Combatant foe) = (session.Combatants[0], session.Combatants[1]);
        session.TryPlayCard(hero, Stance(hero, "guard"), null);
        session.EndTurn(hero);
        Assert.True(session.TryPlayCard(foe, foe.Cards.Hand[0], hero));
        Assert.True(hero.Hp < 30);
        Assert.Equal(30, foe.Hp);
    }

    [Fact]
    public void AWaitingStaff_ThrowsTheAttackerBack_BeforeHisBlow()
    {
        CombatSession session = Duel(new[] { Waiting(push: 2) }, new[] { TestCards.Bite });
        (Combatant hero, Combatant foe) = (session.Combatants[0], session.Combatants[1]);
        session.TryPlayCard(hero, Stance(hero, "waiting"), null);
        session.EndTurn(hero);
        CardInstance bite = foe.Cards.Hand[0];
        Assert.True(session.TryPlayCard(foe, bite, hero));
        Assert.Equal(30, hero.Hp);
        Assert.Equal(27, foe.Hp);
        Assert.Equal(3, foe.Position.DistanceTo(hero.Position));
        // Son coup n'est pas parti : la carte et ses points lui restent.
        Assert.Contains(bite, foe.Cards.Hand);
        Assert.Equal(10, foe.DecisionPoints);
    }

    [Fact]
    public void AWaitingShield_TakesDecisionPoints_FromWhoWalksIn()
    {
        CombatSession session = Duel(new[] { Waiting(daze: 2) }, new[] { TestCards.Bite }, apart: 3);
        (Combatant hero, Combatant foe) = (session.Combatants[0], session.Combatants[1]);
        session.TryPlayCard(hero, Stance(hero, "waiting"), null);
        session.EndTurn(hero);
        Assert.True(session.TryMove(foe, new HexCoord(1, 0)));
        Assert.Equal(27, foe.Hp);
        Assert.Equal(8, foe.DecisionPoints);
        Assert.Null(hero.Brace);
    }

    [Fact]
    public void AnArmedFoe_ObeysTheSameRule()
    {
        CombatSession session = Duel(new[] { TestCards.Strike }, new[] { TestCards.Bite, Guard(), Waiting() }, ai: new AiProfile());
        (Combatant hero, Combatant foe) = (session.Combatants[0], session.Combatants[1]);
        Assert.Single(foe.Cards.Hand);
        session.EndTurn(hero);
        MonsterBrain.PlayTurn(session, foe);
        // Il frappe d'abord ; ce qui lui reste passe dans une posture.
        Assert.True(hero.Hp < 30);
        Assert.True(foe.OnGuard || foe.Brace is not null);
    }
}
