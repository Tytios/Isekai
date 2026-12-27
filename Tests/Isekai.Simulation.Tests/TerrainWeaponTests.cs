using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.AI;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>Le terrain comme arme (§7.14) : poussées, chutes, feu, glace, toiles.</summary>
public class TerrainWeaponTests
{
    private static readonly CardDefinition Shove = new()
    {
        Id = "shove", Name = "Bousculade", Cost = 3, Effects = new ICardEffect[] { new DamageEffect(2), new PushEffect(2) },
    };

    private static readonly CardDefinition Flame = new()
    {
        Id = "flame", Name = "Flamme", Cost = 3, MaxRange = 4, Effects = new ICardEffect[] { new DamageEffect(1), new GroundEffect(GroundKind.Fire) },
    };

    private static (CombatSession Combat, Combatant Hero, Combatant Monster) Fight(HexMap map, int hp = 30, HexDirection? wind = null, bool heavy = false)
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero, Shove, Flame);
        var monster = new Combatant(2, "Monstre", "monster", Team.Monsters, 1, hp, 10, new HexCoord(1, 0), new[] { TestCards.Bite }, new SeededRandom(2), new AiProfile()) { IsHeavy = heavy };
        var combat = new CombatSession(map, new[] { hero, monster }, new CombatRules(), new SeededRandom(7)) { Wind = wind };
        combat.Start();
        return (combat, hero, monster);
    }

    private static void Pass(CombatSession combat, int turns)
    {
        for (int i = 0; i < turns; i++)
        {
            combat.EndTurn(combat.Current!);
        }
    }

    [Theory]
    [InlineData(GroundKind.Bramble, true)]
    [InlineData(GroundKind.Amber, false)]
    public void BramblesAndAmber_SlowDown_ButOnlyBramblesBurn(GroundKind kind, bool burns)
    {
        (CombatSession combat, Combatant hero, _) = Fight(TestCards.OpenField(), wind: HexDirection.East);
        var cell = new HexCoord(0, 1);
        int free = combat.ReachableCells(hero)[cell];
        combat.ChangeGround(cell, kind);
        Assert.Equal(kind, combat.Ground.KindAt(cell));
        Assert.True(combat.ReachableCells(hero)[cell] > free);
        combat.ChangeGround(cell, GroundKind.Fire);
        Assert.Equal(burns ? GroundKind.Fire : GroundKind.Amber, combat.Ground.KindAt(cell));
    }

    [Fact]
    public void Push_MovesTheTargetStraightBack()
    {
        (CombatSession combat, Combatant hero, Combatant monster) = Fight(TestCards.OpenField());

        Assert.True(combat.TryPlayCard(hero, TestCards.InHand(hero, Shove), monster));

        Assert.Equal(new HexCoord(3, 0), monster.Position);
        Assert.Equal(28, monster.Hp);
    }

    [Theory]
    [InlineData(HexFeature.Rock)]
    [InlineData(HexFeature.Trees)]
    [InlineData(HexFeature.Stump)]
    public void Push_AgainstAnObstacle_Hurts(HexFeature feature)
    {
        HexMap map = TestCards.OpenField();
        map[new HexCoord(3, 0)] = new HexCell(HexTerrain.Grass, feature);
        (CombatSession combat, Combatant hero, Combatant monster) = Fight(map);

        combat.TryPlayCard(hero, TestCards.InHand(hero, Shove), monster);

        Assert.Equal(new HexCoord(2, 0), monster.Position);
        Assert.Equal(30 - 2 - 3, monster.Hp);
    }

    [Fact]
    public void Push_IntoAnotherFighter_HurtsBoth()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero, Shove);
        Combatant first = TestCards.Monster(new HexCoord(1, 0), hp: 30);
        var second = new Combatant(3, "Autre", "monster", Team.Monsters, 1, 30, 10, new HexCoord(2, 0), new[] { TestCards.Bite }, new SeededRandom(3), new AiProfile());
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, first, second);

        combat.TryPlayCard(hero, TestCards.InHand(hero, Shove), first);

        Assert.Equal(new HexCoord(1, 0), first.Position);
        Assert.Equal(25, first.Hp);
        Assert.Equal(27, second.Hp);
    }

    [Fact]
    public void Push_OffAMound_MakesItFall_AndPushingUpHitsTheSlope()
    {
        HexMap map = TestCards.OpenField();
        map[new HexCoord(1, 0)] = new HexCell(HexTerrain.Grass, Height: 2);
        (CombatSession combat, Combatant hero, Combatant monster) = Fight(map);

        combat.TryPlayCard(hero, TestCards.InHand(hero, Shove), monster);

        // La chute l'arrête au pied de la butte.
        Assert.Equal(new HexCoord(2, 0), monster.Position);
        Assert.Equal(30 - 2 - 6, monster.Hp);
        Assert.Equal(PushEnd.Wall, combat.ForecastPush(new HexCoord(3, 0), monster, 1).End);
    }

    [Fact]
    public void Push_IntoWater_CostsPointsNextTurn()
    {
        HexMap map = TestCards.OpenField();
        map[new HexCoord(2, 0)] = new HexCell(HexTerrain.Water);
        (CombatSession combat, Combatant hero, Combatant monster) = Fight(map);

        combat.TryPlayCard(hero, TestCards.InHand(hero, Shove), monster);
        Assert.Equal(new HexCoord(1, 0), monster.Position);
        combat.EndTurn(hero);

        Assert.Equal(8, monster.DecisionPoints);
        Pass(combat, 2);
        Assert.Equal(10, monster.DecisionPoints);
    }

    [Fact]
    public void Heavy_DoesNotMove()
    {
        (CombatSession combat, Combatant hero, Combatant monster) = Fight(TestCards.OpenField(), heavy: true);

        combat.TryPlayCard(hero, TestCards.InHand(hero, Shove), monster);

        Assert.Equal(new HexCoord(1, 0), monster.Position);
    }

    [Fact]
    public void PerfectParry_AlsoCancelsThePush()
    {
        (CombatSession combat, Combatant hero, Combatant monster) = Fight(TestCards.OpenField());
        combat.SetDefense(monster, DefenseOutcome.Perfect);

        combat.TryPlayCard(hero, TestCards.InHand(hero, Shove), monster);

        Assert.Equal(new HexCoord(1, 0), monster.Position);
        Assert.Equal(30, monster.Hp);
    }

    [Fact]
    public void Push_OutOfReach_SavesFromAPreparedStrike()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero, Shove, Shove);
        Combatant monster = TestCards.Monster(new HexCoord(1, 0), hp: 40, deck: TestCards.PreparedBlow);
        CombatSession combat = TestCards.Start(TestCards.OpenField(), monster, hero);
        combat.TryPlayCard(monster, TestCards.InHand(monster, TestCards.PreparedBlow), hero);
        combat.EndTurn(monster);

        combat.TryPlayCard(hero, TestCards.InHand(hero, Shove), monster);
        combat.EndTurn(hero);

        Assert.Equal(30, hero.Hp);
    }

    [Fact]
    public void ThePlan_ShowsThePushExactly()
    {
        HexMap map = TestCards.OpenField();
        map[new HexCoord(3, 0)] = new HexCell(HexTerrain.Grass, HexFeature.Rock);
        (CombatSession combat, Combatant hero, Combatant monster) = Fight(map);
        var planner = new TurnPlanner(combat, hero);

        Assert.True(planner.TryAddCard(TestCards.InHand(hero, Shove), monster));
        Assert.Equal((new HexCoord(2, 0), 25), (planner.Project(monster).Position, planner.Project(monster).Hp));
        Assert.Equal((new HexCoord(1, 0), 30), (monster.Position, monster.Hp));

        planner.Execute();
        Assert.Equal((new HexCoord(2, 0), 25), (monster.Position, monster.Hp));
    }

    [Fact]
    public void Fire_BurnsWhoStandsInIt_AndDiesOut()
    {
        (CombatSession combat, Combatant hero, Combatant monster) = Fight(TestCards.OpenField());
        combat.TryPlayCard(hero, TestCards.InHand(hero, Flame), monster);
        Assert.Equal(GroundKind.Fire, combat.Ground.KindAt(monster.Position));

        combat.EndTurn(hero);
        Assert.Equal(30 - 1 - 2, monster.Hp);

        // Sans vent ni bois, rien d'autre ne prend ; la cendre ne se rallume pas.
        Pass(combat, 4);
        Assert.True(combat.Ground.IsEmpty);
        Assert.False(combat.ChangeGround(new HexCoord(1, 0), GroundKind.Fire));
    }

    [Fact]
    public void Fire_FollowsTheWind_AndJumpsToWood()
    {
        HexMap map = TestCards.OpenField();
        HexCoord tree = new(1, -1);
        map[tree] = new HexCell(HexTerrain.Grass, HexFeature.Trees);
        (CombatSession combat, _, _) = Fight(map, wind: HexDirection.East);
        combat.ChangeGround(new HexCoord(1, 0), GroundKind.Fire);

        List<HexCoord> announced = combat.NextFires();
        Assert.Equal(new[] { new HexCoord(1, 0).Neighbor(HexDirection.East), tree }.OrderBy(c => c.Q).ThenBy(c => c.R), announced);

        Pass(combat, 2);
        Assert.All(announced, c => Assert.Equal(GroundKind.Fire, combat.Ground.KindAt(c)));
    }

    [Fact]
    public void Fire_AlwaysEndsByItself()
    {
        HexMap map = TestCards.OpenField();
        foreach (HexCoord cell in HexCoord.Ring(HexCoord.Zero, 4))
        {
            map[cell] = new HexCell(HexTerrain.Grass, HexFeature.Trees);
        }

        (CombatSession combat, _, _) = Fight(map, hp: 500, wind: HexDirection.West);
        combat.ChangeGround(new HexCoord(-3, 0), GroundKind.Fire);
        for (int i = 0; i < 80 && !combat.Ground.IsEmpty; i++)
        {
            Pass(combat, 1);
        }

        Assert.True(combat.Ground.IsEmpty);
    }

    [Fact]
    public void WalkingThroughFire_Hurts_AndTheEqualPathAvoidsIt()
    {
        (CombatSession combat, Combatant hero, _) = Fight(TestCards.OpenField());
        // Deux chemins de deux pas mènent en (-1, 2) : l'un d'eux brûle.
        HexCoord goal = new(-1, 2);
        combat.ChangeGround(new HexCoord(0, 1), GroundKind.Fire);
        Assert.True(combat.TryMove(hero, goal));
        Assert.Equal(30, hero.Hp);

        combat.ChangeGround(new HexCoord(-1, 1), GroundKind.Fire);
        Assert.Equal(combat.FireDamage(hero), combat.FireOnTheWay(hero, new HexCoord(-1, 1)));
        Assert.True(combat.TryMove(hero, new HexCoord(-1, 1)));
        Assert.Equal(28, hero.Hp);
    }

    [Fact]
    public void AFighter_CanDieOnTheWay_WhereTheFireTakesHim()
    {
        (CombatSession combat, Combatant hero, Combatant monster) = Fight(TestCards.OpenField(), hp: 2);
        combat.EndTurn(hero);
        combat.ChangeGround(new HexCoord(2, 0), GroundKind.Fire);

        Assert.True(combat.TryMove(monster, new HexCoord(2, 0)));
        Assert.False(monster.IsAlive);
        Assert.Equal(CombatOutcome.Victory, combat.Outcome);
    }

    [Fact]
    public void Frost_MakesWaterCrossable_ThenItMelts()
    {
        HexMap map = TestCards.OpenField();
        HexCoord pond = new(-1, 0);
        map[pond] = new HexCell(HexTerrain.Water);
        (CombatSession combat, _, _) = Fight(map);
        Assert.DoesNotContain(pond, combat.ReachableCells(combat.Current!).Keys);

        Assert.True(combat.ChangeGround(pond, GroundKind.Ice));
        Assert.Contains(pond, combat.ReachableCells(combat.Current!).Keys);

        Pass(combat, 6);
        Assert.False(combat.CanStand(pond));
    }

    [Fact]
    public void IceHolds_WhileSomeoneStandsOnIt()
    {
        HexMap map = TestCards.OpenField();
        HexCoord pond = new(-1, 0);
        map[pond] = new HexCell(HexTerrain.Water);
        (CombatSession combat, Combatant hero, _) = Fight(map);
        combat.ChangeGround(pond, GroundKind.Ice);
        combat.TryMove(hero, pond);

        Pass(combat, 12);
        Assert.True(combat.CanStand(pond));
        Assert.False(combat.ChangeGround(pond, GroundKind.Fire));
    }

    [Fact]
    public void APushedFighter_SlidesOnIce()
    {
        (CombatSession combat, _, Combatant monster) = Fight(TestCards.OpenField());
        combat.ChangeGround(new HexCoord(2, 0), GroundKind.Ice);
        combat.ChangeGround(new HexCoord(3, 0), GroundKind.Ice);

        Assert.Equal(new HexCoord(4, 0), combat.ForecastPush(HexCoord.Zero, monster, 1).Path[^1]);
    }

    [Fact]
    public void AWeb_SlowsWalkers_StopsPushes_AndBurns()
    {
        (CombatSession combat, Combatant hero, Combatant monster) = Fight(TestCards.OpenField());
        HexCoord web = new(-1, 0);
        combat.ChangeGround(web, GroundKind.Web);
        Assert.Equal(3, combat.ReachableCells(hero)[web]);

        combat.ChangeGround(new HexCoord(2, 0), GroundKind.Web);
        Assert.Equal(new HexCoord(2, 0), combat.ForecastPush(HexCoord.Zero, monster, 3).Path[^1]);

        Assert.True(combat.ChangeGround(web, GroundKind.Fire));
        Assert.Equal(1, combat.ReachableCells(hero)[web]);
    }

    [Fact]
    public void ThePreview_LeavesTheRealGroundAlone()
    {
        (CombatSession combat, Combatant hero, Combatant monster) = Fight(TestCards.OpenField());
        var planner = new TurnPlanner(combat, hero);

        Assert.True(planner.TryAddCard(TestCards.InHand(hero, Flame), monster));

        Assert.False(planner.Projected.Ground.IsEmpty);
        Assert.True(combat.Ground.IsEmpty);
    }

    [Fact]
    public void TheAi_WalksAroundFire_AndLeavesABurningCell()
    {
        (CombatSession combat, Combatant hero, Combatant monster) = Fight(TestCards.OpenField(), hp: 30);
        combat.TryMove(hero, new HexCoord(-3, 0));
        combat.ChangeGround(monster.Position, GroundKind.Fire);
        combat.EndTurn(hero);

        MonsterBrain.PlayTurn(combat, monster);

        Assert.NotEqual(GroundKind.Fire, combat.Ground.KindAt(monster.Position));
        Assert.Equal(28, monster.Hp);
    }

    [Fact]
    public void BigBeasts_TakeAShareOfTheirHealth()
    {
        (CombatSession combat, _, Combatant monster) = Fight(TestCards.OpenField(), hp: 200);

        Assert.Equal(10, combat.FireDamage(monster));
        Assert.Equal(16, combat.ShockDamage(monster));
    }

    private static readonly CardDefinition Bolt = new()
    {
        Id = "bolt", Name = "Éclair", Cost = 2, MaxRange = 5, Effects = new ICardEffect[] { new DamageEffect(1), new CurrentEffect(4) },
    };

    /// <summary>Le héros en (0,0), le monstre en (2,0), un second monstre en (5,0) ; de l'eau où l'on veut.</summary>
    private static (CombatSession Combat, Combatant Hero, Combatant Near, Combatant Far) Storm(bool damp, params HexCoord[] water)
    {
        HexMap map = TestCards.OpenField(8);
        foreach (HexCoord cell in water)
        {
            map[cell] = new HexCell(HexTerrain.Water, HexFeature.None);
        }

        Combatant Foe(int id, HexCoord at) => new(id, "Monstre", "monster", Team.Monsters, 1, 30, 10, at, new[] { TestCards.Bite }, new SeededRandom(2), new AiProfile());
        Combatant hero = TestCards.Hero(HexCoord.Zero, Bolt);
        Combatant near = Foe(2, new HexCoord(2, 0));
        Combatant far = Foe(3, new HexCoord(5, 0));
        var combat = new CombatSession(map, new[] { hero, near, far }, new CombatRules(), new SeededRandom(7)) { Damp = damp };
        combat.Start();
        return (combat, hero, near, far);
    }

    [Fact]
    public void Current_NeedsWater()
    {
        (CombatSession combat, Combatant hero, Combatant near, Combatant far) = Storm(false);

        Assert.Empty(combat.Conducted(hero, near));
        Assert.True(combat.TryPlayCard(hero, TestCards.InHand(hero, Bolt), near));
        Assert.Equal(29, near.Hp);
        Assert.Equal(30, far.Hp);
    }

    [Fact]
    public void Current_RunsAlongTheSameWater_AndSparesTheCaster()
    {
        (CombatSession combat, Combatant hero, Combatant near, Combatant far) = Storm(false, new HexCoord(1, 1), new HexCoord(2, 1), new HexCoord(3, 1), new HexCoord(4, 1));

        Assert.Equal(new[] { near, far }, combat.Conducted(hero, near));
        Assert.True(combat.TryPlayCard(hero, TestCards.InHand(hero, Bolt), near));
        Assert.Equal(25, near.Hp);
        Assert.Equal(26, far.Hp);
        Assert.Equal(hero.MaxHp, hero.Hp);
    }

    [Fact]
    public void Current_StopsAtIce()
    {
        (CombatSession combat, Combatant hero, Combatant near, _) = Storm(false, new HexCoord(2, 1), new HexCoord(3, 1), new HexCoord(4, 1));
        combat.ChangeGround(new HexCoord(3, 1), GroundKind.Ice);

        Assert.Equal(new[] { near }, combat.Conducted(hero, near));
    }

    [Fact]
    public void Rain_CarriesTheCurrentToNeighboursOnly()
    {
        (CombatSession combat, Combatant hero, Combatant near, _) = Storm(true);

        Assert.Equal(new[] { near }, combat.Conducted(hero, near));
    }

    private static (CombatSession Combat, Combatant Hero, Combatant Monster) Boulder(int monsterAt, HexCoord? water = null)
    {
        HexMap map = TestCards.OpenField(8);
        map[new HexCoord(1, 0)] = new HexCell(HexTerrain.Grass, HexFeature.Rock);
        if (water is { } cell)
        {
            map[cell] = new HexCell(HexTerrain.Water, HexFeature.None);
        }

        Combatant hero = TestCards.Hero(HexCoord.Zero, Shove);
        var monster = new Combatant(2, "Monstre", "monster", Team.Monsters, 1, 30, 10, new HexCoord(monsterAt, 0), new[] { TestCards.Bite }, new SeededRandom(2), new AiProfile());
        var combat = new CombatSession(map, new[] { hero, monster }, new CombatRules(), new SeededRandom(7));
        combat.Start();
        return (combat, hero, monster);
    }

    [Fact]
    public void Rock_CrushesTheFirstInItsWay_AndOpensThePassage()
    {
        (CombatSession combat, Combatant hero, Combatant monster) = Boulder(4);
        int before = hero.DecisionPoints;
        Assert.False(combat.CanStand(new HexCoord(1, 0)));

        Assert.True(combat.TryTopple(hero, new HexCoord(1, 0)));

        Assert.Equal(30 - (combat.ShockDamage(monster) * 2), monster.Hp);
        Assert.Equal(before - combat.Rules.ToppleCost, hero.DecisionPoints);
        Assert.True(combat.CanStand(new HexCoord(1, 0)));
        Assert.Equal(GroundKind.Rubble, combat.Ground.KindAt(new HexCoord(3, 0)));
        Assert.Contains(new HexCoord(1, 0), combat.ReachableCells(hero).Keys);
        Assert.False(combat.TryTopple(hero, new HexCoord(1, 0)));
    }

    [Fact]
    public void Rock_RollsOnlySoFar_OrSinks()
    {
        (CombatSession combat, Combatant hero, Combatant monster) = Boulder(6);
        Assert.Equal(new HexCoord(4, 0), combat.ForecastTopple(hero.Position, new HexCoord(1, 0)).End);
        Assert.Equal(30, monster.Hp);

        (combat, hero, _) = Boulder(6, new HexCoord(3, 0));
        ToppleForecast roll = combat.ForecastTopple(hero.Position, new HexCoord(1, 0));
        Assert.True(roll.Sinks);
        Assert.True(combat.TryTopple(hero, new HexCoord(1, 0)));
        Assert.Empty(combat.Ground.CellsOf(GroundKind.Rubble));
    }

    [Fact]
    public void Rock_InTheQueue_LeavesTheRealFightAlone_AndTravels()
    {
        (CombatSession combat, Combatant hero, Combatant monster) = Boulder(4);
        var plan = new TurnPlanner(combat, hero);

        Assert.True(plan.TryAddTopple(new HexCoord(1, 0)));

        Assert.True(plan.Project(monster).Hp < 30);
        Assert.Equal(30, monster.Hp);
        Assert.True(combat.IsRock(new HexCoord(1, 0)));
        string wire = System.Text.Json.JsonSerializer.Serialize(plan.ToSteps());
        List<CombatStep> back = System.Text.Json.JsonSerializer.Deserialize<List<CombatStep>>(wire)!;
        Assert.IsType<PlannedTopple>(Assert.Single(TurnPlanner.FromSteps(combat, hero, back).Actions));

        (CombatSession twin, _, _) = Boulder(4);
        Assert.True(twin.Apply(back[0]) && combat.Apply(back[0]));
        Assert.Equal(combat.Digest(), twin.Digest());
    }
}
