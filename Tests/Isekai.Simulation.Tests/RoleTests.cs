using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.AI;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Network;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>La tenaille, ceux qui encaissent, ceux qui soignent, ceux qui chapardent, et les gestes appris des bêtes.</summary>
public class RoleTests
{
    private static readonly CardDefinition Twin = new() { Id = "twin", Name = "Deux coups", Cost = 4, Effects = new ICardEffect[] { new DamageEffect(2, Hits: 2) } };

    private static readonly CardDefinition Salve = new()
    {
        Id = "salve", Name = "Onguent", Kind = CardKind.Skill, Targeting = CardTargeting.Self, Cost = 5, Effects = new ICardEffect[] { new MendAllyEffect(4, 3) },
    };

    private static readonly CardDefinition Stone = new() { Id = "stone", Name = "Pierre", ItemId = "find", Cost = 2, MinRange = 2, MaxRange = 4, Effects = new ICardEffect[] { new DamageEffect(3) } };

    private static Combatant Foe(int id, HexCoord at, int hp = 20, AiProfile? ai = null, params CardDefinition[] deck)
        => new(id, "Bête " + id, "beast", Team.Monsters, 1, hp, 10, at, deck.Length == 0 ? new[] { TestCards.Bite } : deck, new SeededRandom(id), ai ?? new AiProfile());

    private static CardDefinition Trick(ICardEffect effect, int range = 3) => new() { Id = "trick", Name = "Tour", Cost = 2, MinRange = 1, MaxRange = range, Effects = new[] { effect } };

    [Fact]
    public void Pincer_HurtsMore_AgainstAFriendOrATree_ButNotFromAfar()
    {
        HexMap field = TestCards.OpenField();
        field[new HexCoord(0, 2)] = new HexCell(HexTerrain.Grass, HexFeature.Trees);
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant one = Foe(2, new HexCoord(1, 0));
        Combatant behind = Foe(3, new HexCoord(-1, 0));
        Combatant pinned = Foe(4, new HexCoord(0, 1));
        CombatSession combat = TestCards.Start(field, hero, one, behind, pinned);

        // Deux bêtes face à face autour du héros : chacune frappe plus fort.
        Assert.Equal(2, combat.PincerBonus(one, one.Position, hero, TestCards.Bite));
        Assert.Equal(2, combat.PincerBonus(behind, behind.Position, hero, TestCards.Bite));
        Assert.Equal(1, combat.PincerBonus(one, one.Position, hero, Twin));
        Assert.Equal(0, combat.PincerBonus(pinned, pinned.Position, hero, TestCards.Bite));
        Assert.Equal(0, combat.PincerBonus(one, new HexCoord(2, 0), hero, TestCards.Bite));
        // Seul, le héros se sert du décor.
        Assert.Equal(2, combat.PincerBonus(hero, hero.Position, pinned, TestCards.Strike));
        Assert.Equal(0, combat.PincerBonus(hero, hero.Position, one, TestCards.Strike));

        List<PincerEvent> caught = TestCards.Record<PincerEvent>(combat);
        int plain = combat.PreviewDamage(hero, one, 4, TestCards.Strike);
        Assert.True(combat.TryPlayCard(hero, TestCards.InHand(hero, TestCards.Strike), pinned));
        Assert.Equal(20 - plain - 2, pinned.Hp);
        Assert.Single(caught);
    }

    [Fact]
    public void ALoneBeast_PrefersTheSideWhereItsPreyIsCaught()
    {
        HexMap field = TestCards.OpenField();
        field[new HexCoord(0, -1)] = new HexCell(HexTerrain.Grass, HexFeature.Rock);
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant beast = Foe(2, new HexCoord(2, 1), ai: new AiProfile { SeeksContact = true });
        CombatSession combat = TestCards.Start(field, hero, beast);
        combat.EndTurn(hero);
        CombatDecision step = MonsterBrain.Decide(combat, beast);
        Assert.Equal(CombatDecisionKind.Move, step.Kind);
        Assert.Equal(new HexCoord(0, 1), step.Destination);
    }

    [Fact]
    public void AGuard_TakesTheFirstBlowOfEachRound()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero, TestCards.Strike, TestCards.Strike);
        Combatant weak = Foe(2, new HexCoord(1, 0));
        Combatant guard = Foe(3, new HexCoord(2, 0), ai: new AiProfile { Guards = true });
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, weak, guard);
        Assert.Equal(guard, combat.GuardOf(weak, hero));

        combat.TryPlayCard(hero, hero.Cards.Hand[0], weak);
        Assert.Equal(20, weak.Hp);
        Assert.True(guard.Hp < 20);
        Assert.Null(combat.GuardOf(weak, hero));
        combat.TryPlayCard(hero, hero.Cards.Hand[0], weak);
        Assert.True(weak.Hp < 20);
        // Personne ne couvre celui qui couvre.
        Assert.Null(combat.GuardOf(guard, hero));
    }

    /// <summary>Le chef ne prend pas les coups de ses sorciers : on touche celui qu'on vise (retour de l'auteur du 30/12/2026).</summary>
    [Fact]
    public void AMaster_ShieldsNobody()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero, TestCards.Strike);
        Combatant weak = Foe(2, new HexCoord(1, 0));
        Combatant master = Foe(3, new HexCoord(2, 0), ai: new AiProfile { Guards = true });
        var plan = new MasterPlan(master.Id, "Coup", 5, GroundKind.Fire, BlowShape.Ring, 1, BlowShape.Ring, 1, 0, string.Empty);
        var combat = new CombatSession(TestCards.OpenField(), new[] { hero, weak, master }, new CombatRules(), new SeededRandom(7)) { Master = plan };
        combat.Start();
        Assert.Null(combat.GuardOf(weak, hero));
        combat.TryPlayCard(hero, hero.Cards.Hand[0], weak);
        Assert.Equal((true, 20), (weak.Hp < 20, master.Hp));
    }

    [Fact]
    public void AHealer_MendsTheMostHurt_AndOnlyWhenItIsNotWasted()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant hurt = Foe(2, new HexCoord(4, 0), hp: 20);
        Combatant healer = Foe(3, new HexCoord(5, 0), ai: new AiProfile { KeepsDistance = true }, deck: Salve);
        CombatSession combat = TestCards.Start(TestCards.OpenField(6), hero, healer, hurt);
        Assert.Null(combat.MostHurt(healer, 3));
        combat.EndTurn(hero);
        Assert.NotEqual(CombatDecisionKind.PlayCard, MonsterBrain.Decide(combat, healer).Kind);

        combat.DealDamage(hero, hurt, 8);
        int before = hurt.Hp;
        CombatDecision mend = MonsterBrain.Decide(combat, healer);
        Assert.Equal(CombatDecisionKind.PlayCard, mend.Kind);
        Assert.True(MonsterBrain.Execute(combat, healer, mend));
        Assert.Equal(before + 4, hurt.Hp);
    }

    [Fact]
    public void AThief_RunsForTheStone_ThrowsIt_OrGivesItBackByDying()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant thief = Foe(2, new HexCoord(5, 0), ai: new AiProfile { Scavenges = true });
        CombatSession combat = TestCards.Start(TestCards.OpenField(6), hero, thief);
        combat.Drop(new HexCoord(3, 0), Stone);
        combat.EndTurn(hero);
        MonsterBrain.PlayTurn(combat, thief);
        Assert.Empty(combat.Litter);
        Assert.True(thief.Cards.Belt.Count == 0 ? hero.Hp < hero.MaxHp : thief.Cards.Belt.Single().Definition == Stone);

        Combatant other = Foe(2, new HexCoord(1, 0), hp: 1, ai: new AiProfile { Scavenges = true });
        other.Cards.AddToBelt(new CardInstance(Stone));
        Combatant avenger = TestCards.Hero(HexCoord.Zero);
        combat = TestCards.Start(TestCards.OpenField(), avenger, other, Foe(3, new HexCoord(5, 0)));
        List<LitterDroppedEvent> dropped = TestCards.Record<LitterDroppedEvent>(combat);
        combat.TryPlayCard(avenger, TestCards.InHand(avenger, TestCards.Strike), other);
        Assert.Equal(new HexCoord(1, 0), Assert.Single(dropped).Cell);
        Assert.Equal(Stone, combat.Litter[new HexCoord(1, 0)].Definition);
    }

    [Fact]
    public void TheRoles_TravelToTheOtherScreen()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero, TestCards.Strike);
        CombatSession combat = new(TestCards.OpenField(), new[] { hero, Foe(2, new HexCoord(4, 0), ai: new AiProfile { Guards = true, Scavenges = true }) }, new CombatRules(), new SeededRandom(1));
        FightSheet sheet = FightSheet.Of(combat, TestCards.OpenField(), 5, World.ArenaPlace.Plain, 1);
        CombatSession other = sheet.Build(new CombatRules(), c => new[] { TestCards.Strike, TestCards.Bite }.FirstOrDefault(k => k.Id == c.Id), _ => null)!;
        Assert.True(other.Combatants.Single(c => c.Id == 2).Ai is { Guards: true, Scavenges: true });
    }

    [Fact]
    public void Pull_TradePlaces_Rob_AndBulwark_DoWhatTheySay()
    {
        CardDefinition pull = Trick(new PullEffect(3), 4), trade = Trick(new TradePlacesEffect()), rob = Trick(new RobEffect(2)), wall = Trick(new BulwarkEffect(3, 6), 1);
        Combatant hero = new(1, "Héros", "hero", Team.Players, 1, 30, 20, HexCoord.Zero, new[] { pull, trade, rob, wall }, new SeededRandom(1));
        Combatant beast = Foe(2, new HexCoord(3, 0), hp: 40);
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, beast);

        Assert.True(combat.TryPlayCard(hero, TestCards.InHand(hero, pull), beast));
        Assert.Equal(new HexCoord(1, 0), beast.Position);
        Assert.True(combat.TryPlayCard(hero, TestCards.InHand(hero, trade), beast));
        Assert.Equal((new HexCoord(1, 0), HexCoord.Zero), (hero.Position, beast.Position));
        Assert.True(combat.TryPlayCard(hero, TestCards.InHand(hero, rob), beast));
        Assert.Equal(8, combat.ExpectedDecisionPoints(beast));

        combat.AddBlock(hero, 4);
        int before = beast.Hp;
        Assert.True(combat.TryPlayCard(hero, TestCards.InHand(hero, wall), beast));
        Assert.Equal(before - 7, beast.Hp);
        Assert.Equal(4, hero.Block);
    }

    [Fact]
    public void Notes_BringTheLastAttackBack_AndTheGiantGivesSteps()
    {
        CardDefinition notes = new() { Id = "notes", Name = "Notes", Kind = CardKind.Skill, Targeting = CardTargeting.Self, Cost = 2, Effects = new ICardEffect[] { new RereadEffect(), new StrideEffect(3) } };
        Combatant hero = TestCards.Hero(HexCoord.Zero, TestCards.Strike, notes);
        Combatant beast = Foe(2, new HexCoord(1, 0), hp: 40);
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, beast);
        int steps = combat.MaxSteps(hero);
        combat.TryPlayCard(hero, TestCards.InHand(hero, TestCards.Strike), beast);
        combat.TryPlayCard(hero, TestCards.InHand(hero, notes), null);
        Assert.Contains(hero.Cards.Hand, c => c.Definition == TestCards.Strike);
        Assert.Equal(steps + 3, combat.MaxSteps(hero));
        Assert.Equal(4, hero.DecisionPoints);
    }
}
