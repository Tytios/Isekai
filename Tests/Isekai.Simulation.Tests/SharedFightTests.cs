using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.AI;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Network;
using Isekai.Simulation.World;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>Un combat suivi sur deux écrans (§12) : deux héros jouent ensemble, et les deux ordinateurs voient la même chose.</summary>
public class SharedFightTests
{
    private static readonly CardDefinition[] Known =
    {
        TestCards.Strike, TestCards.Parry, TestCards.PreparedBlow, TestCards.Spit, TestCards.Bite, TestCards.SpitStatus,
    };

    private static readonly ComboDefinition Twice = new() { Id = "twice", Name = "Doublé", Sequence = new[] { "strike", "strike" }, Damage = 3, PerfectDamage = 5 };

    private static Combatant Friend(HexCoord position, params CardDefinition[] deck)
        => new(3, "Ami", "guest", Team.Players, 1, 30, 10, position, deck.Length == 0 ? new[] { TestCards.Strike, TestCards.Strike, TestCards.Parry, TestCards.PreparedBlow } : deck, new SeededRandom(5)) { Combos = new[] { Twice }, CritChance = 30 };

    private static CardDefinition? Find(CardSheet sheet) => Known.FirstOrDefault(c => c.Id == sheet.Id);

    private static CombatSession Mirror(FightSheet sheet)
        => sheet.Build(new CombatRules(), Find, id => id == Twice.Id ? Twice : null)!;

    /// <summary>Ce que le réseau en fait.</summary>
    private static T Travel<T>(T message)
        where T : NetMessage => Assert.IsType<T>(NetCodec.Decode(NetCodec.Encode(message)));

    private static TurnPlanner PlanOf(CombatSession combat, Combatant actor)
    {
        var plan = new TurnPlanner(combat, actor);
        Combatant? foe = combat.EnemiesOf(actor).OrderBy(e => e.Position.DistanceTo(actor.Position)).FirstOrDefault();
        if (foe is not null && plan.Projected.ReachableCells(plan.Ghost).Keys.Where(c => c.DistanceTo(foe.Position) == 1).OrderBy(c => c.Q).ThenBy(c => c.R).Cast<HexCoord?>().FirstOrDefault() is { } spot && spot != actor.Position)
        {
            plan.TryAddMove(spot);
        }

        foreach (CardInstance card in actor.Cards.Hand.ToList())
        {
            plan.TryAddCard(card, card.Definition.Targeting == CardTargeting.Self ? null : foe);
        }

        return plan;
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    public void TheOtherScreen_FollowsTheWholeFight(int seed)
    {
        HexMap map = TestCards.OpenField();
        map[new HexCoord(0, 2)] = new HexCell(HexTerrain.Grass, HexFeature.Trees, 0);
        map[new HexCoord(2, 1)] = new HexCell(HexTerrain.Grass, HexFeature.None, 1);
        Combatant hero = TestCards.Hero(new HexCoord(-2, 0)), friend = Friend(new HexCoord(-2, 1));
        var wolf = new Combatant(4, "Loup", "wolf", Team.Monsters, 2, 40, 10, new HexCoord(2, 0), new[] { TestCards.Bite, TestCards.Spit, TestCards.Bite }, new SeededRandom(9), new AiProfile { PackTactics = true });
        Combatant slime = TestCards.Monster(new HexCoord(2, -1), hp: 25, deck: new[] { TestCards.Spit, TestCards.Bite });
        var combat = new CombatSession(map.Extract(HexCoord.Zero, 4), new[] { hero, friend, slime, wolf }, new CombatRules(), new SeededRandom(seed)) { Wind = HexDirection.East };

        CombatSession other = Mirror(Travel(new FightOpenMessage(FightSheet.Of(combat, map, 4, ArenaPlace.Plain, seed), 3, null, new List<int>())).Sheet);
        Assert.Equal(combat.Digest(), other.Digest());
        int steps = 0;
        combat.Acted += step =>
        {
            FightStepMessage message = Travel(new FightStepMessage(step, combat.Digest()));
            Assert.True(other.Apply(message.Step), step.ToString());
            Assert.Equal(message.Digest, other.Digest());
            steps++;
        };

        Assert.True(combat.TryPlaceBeforeStart(friend, new HexCoord(-1, 0)));
        combat.Start();
        for (int turn = 0; turn < 300 && !combat.IsOver; turn++)
        {
            Combatant current = combat.Current!;
            if (current.Ai is not null)
            {
                combat.SetDefense(friend, (DefenseOutcome)(1 + (turn % 3)));
                MonsterBrain.PlayTurn(combat, current);
                continue;
            }

            var plans = new[] { hero, friend }.Where(combat.CanAct).Select(h => PlanOf(combat, h)).ToList();
            for (bool more = true; more;)
            {
                more = false;
                foreach (TurnPlanner plan in plans)
                {
                    more |= plan.ExecuteNext(skipRefused: true);
                    combat.ResolveCombo(friend, ComboOutcome.Perfect);
                }
            }

            plans.ForEach(p => p.Finish());
        }

        Assert.True(combat.IsOver);
        Assert.Equal(combat.Outcome, other.Outcome);
        Assert.Equal(combat.CardUses.Count, other.CardUses.Count);
        Assert.True(steps > 10);
        Assert.Contains(combat.CardUses, u => u.Source.Ai is not null);
    }

    [Fact]
    public void TwoHeroesInARow_ActTogether_AndTheMonstersWaitForBoth()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero), friend = Friend(new HexCoord(0, 1)), monster = TestCards.Monster(new HexCoord(3, 0));
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, friend, monster);

        Assert.True(combat.CanAct(hero) && combat.CanAct(friend) && !combat.CanAct(monster));
        Assert.True(combat.TryMove(friend, new HexCoord(1, 1)));
        Assert.True(combat.EndTurn(hero));
        Assert.Same(friend, combat.Current);
        Assert.False(combat.TryMove(hero, new HexCoord(-1, 0)));
        Assert.True(combat.EndTurn(friend));
        Assert.Same(monster, combat.Current);
        combat.EndTurn(monster);
        Assert.Equal(2, combat.Round);
        Assert.True(combat.CanAct(hero) && combat.CanAct(friend));
    }

    [Fact]
    public void AnAllyPlayedByTheGame_StillWaitsHisTurn()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero), monster = TestCards.Monster(new HexCoord(3, 0));
        var ally = new Combatant(3, "Allié", "ally", Team.Players, 1, 20, 10, new HexCoord(0, 1), new[] { TestCards.Strike }, new SeededRandom(3), new AiProfile());
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, ally, monster);

        Assert.False(combat.CanAct(ally));
        combat.EndTurn(hero);
        Assert.Same(ally, combat.Current);
    }

    [Fact]
    public void PlansThatGetInEachOthersWay_AreSeenBeforehand_AndSkipped()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero, TestCards.Strike), friend = Friend(new HexCoord(0, 2), TestCards.Parry), monster = TestCards.Monster(new HexCoord(3, 0));
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, friend, monster);
        var mine = new TurnPlanner(combat, hero);
        var his = new TurnPlanner(combat, friend);
        Assert.True(mine.TryAddMove(new HexCoord(0, 1)));
        Assert.True(his.TryAddMove(new HexCoord(0, 1)));
        Assert.True(his.TryAddCard(friend.Cards.Hand[0], null));

        PlannedAction clash = Assert.Single(DuoTurn.Clashes(combat, mine, his));
        Assert.Same(his.Actions[0], clash);
        Assert.Equal(new HexCoord(0, 2), friend.Position);

        Assert.True(mine.ExecuteNext(skipRefused: true));
        Assert.True(his.ExecuteNext(skipRefused: true));
        Assert.Equal(5, friend.Block);
        Assert.False(his.ExecuteNext(skipRefused: true));
    }

    [Fact]
    public void APlan_TravelsAndIsRebuilt()
    {
        Combatant hero = TestCards.Hero(new HexCoord(1, 0)), monster = TestCards.Monster(new HexCoord(3, 0));
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, monster);
        TurnPlanner plan = PlanOf(combat, hero);

        TurnPlanner again = TurnPlanner.FromSteps(combat, hero, Travel(new FightPlanMessage(1, plan.ToSteps(), true)).Steps);

        Assert.True(plan.Actions.Count > 1);
        Assert.Equal(plan.Actions.Count, again.Actions.Count);
        Assert.Equal(plan.Ghost.Position, again.Ghost.Position);
        Assert.Equal(plan.Project(monster).Hp, again.Project(monster).Hp);
    }

    [Fact]
    public void WhenOneHeroFalls_TheOtherFightsOn()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero), friend = Friend(new HexCoord(0, 1)), monster = TestCards.Monster(new HexCoord(1, 0));
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, friend, monster);

        combat.DealDamage(monster, hero, 999);
        Assert.False(combat.IsOver);
        Assert.Same(friend, combat.Current);
        combat.DealDamage(friend, monster, 999);
        Assert.Equal(CombatOutcome.Victory, combat.Outcome);
    }

    [Fact]
    public void WhenAPlayerLeaves_TheGamePlaysHisHero_OrEndsTheFight()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero), friend = Friend(new HexCoord(0, 1)), monster = TestCards.Monster(new HexCoord(3, 0));
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, friend, monster);

        Assert.True(combat.HandOver(friend, new AiProfile()));
        Assert.False(combat.IsOver);
        combat.DealDamage(monster, hero, 999);
        Assert.Equal(CombatOutcome.Defeat, combat.Outcome);
    }

    [Fact]
    public void WhoeverFallsDuringHisOwnTurn_DoesNotFreezeTheFight()
    {
        // Une riposte parfaite peut tuer un monstre au milieu de son tour.
        Combatant hero = TestCards.Hero(HexCoord.Zero), weak = TestCards.Monster(new HexCoord(1, 0), hp: 1);
        var other = new Combatant(3, "Autre", "monster", Team.Monsters, 1, 12, 10, new HexCoord(3, 0), new[] { TestCards.Bite }, new SeededRandom(3), new AiProfile());
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, weak, other);
        combat.EndTurn(hero);
        combat.SetDefense(hero, DefenseOutcome.Perfect);

        Assert.True(combat.TryPlayCard(weak, weak.Cards.Hand[0], hero));

        Assert.False(weak.IsAlive);
        Assert.Same(other, combat.Current);
        Assert.True(combat.CanAct(other));
    }

    [Fact]
    public void AnUnknownCard_RefusesTheFight_InsteadOfGuessing()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero, TestCards.Strike), monster = TestCards.Monster(new HexCoord(3, 0), deck: TestCards.Bite);
        var combat = new CombatSession(TestCards.OpenField(), new[] { hero, monster }, new CombatRules(), new SeededRandom(1));
        FightSheet sheet = FightSheet.Of(combat, TestCards.OpenField(), 5, ArenaPlace.Plain, 1);

        Assert.Null(sheet.Build(new CombatRules(), c => c.Id == "strike" ? TestCards.Strike : null, _ => null));
    }
}
