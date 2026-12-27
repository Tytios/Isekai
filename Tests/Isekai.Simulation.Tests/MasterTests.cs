using System.Linq;
using Isekai.Simulation.AI;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>Maîtres de donjon : grand coup annoncé, colère à mi-vie, salle qui change (§8.3).</summary>
public class MasterTests
{
    private static MasterPlan Plan(GroundKind ground = GroundKind.Rubble, BlowShape shape = BlowShape.Blast)
        => new(1, "Tout son poids", 10, ground, shape, 1, BlowShape.Ring, 2, 2, "Assez !");

    private static (CombatSession Combat, Combatant Hero, Combatant Master) Fight(MasterPlan plan, int gap = 3, int masterHp = 60)
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant master = TestCards.Monster(new HexCoord(gap, 0), hp: masterHp);
        var combat = new CombatSession(TestCards.OpenField(), new[] { hero, master }, new CombatRules(), new SeededRandom(1)) { Master = plan with { Who = master.Id } };
        combat.Start();
        return (combat, hero, master);
    }

    private static void Rounds(CombatSession combat, Combatant hero, Combatant master, int count)
    {
        for (int i = 0; i < count; i++)
        {
            Assert.True(combat.EndTurn(hero));
            Assert.True(combat.EndTurn(master));
        }
    }

    /// <summary>Descend le maître sous la moitié de sa vie, puis lui rend la main.</summary>
    private static void Anger(CombatSession combat, Combatant hero, Combatant master)
    {
        combat.DealDamage(hero, master, (master.MaxHp / 2) + 5);
        combat.EndTurn(hero);
        Assert.True(combat.MasterEnraged);
    }

    [Fact]
    public void Anger_BringsTheRain_OnlyForTheOnesWhoCallIt()
    {
        (CombatSession combat, Combatant hero, Combatant master) = Fight(Plan() with { CallsRain = true });
        Assert.False(combat.Damp);
        Anger(combat, hero, master);
        Assert.True(combat.Damp);

        (combat, hero, master) = Fight(Plan());
        Anger(combat, hero, master);
        Assert.False(combat.Damp);
    }

    [Fact]
    public void Anger_BringsTheKin_AndTheFightIsWonOnlyOnceEveryoneIsDown()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero), master = TestCards.Monster(new HexCoord(3, 0), hp: 60);
        var kin = new Combatant(8, "Frelon", "hornet", Team.Monsters, 1, 5, 6, HexCoord.Zero, new[] { TestCards.Bite }, new SeededRandom(4), new AiProfile());
        var combat = new CombatSession(TestCards.OpenField(), new[] { hero, master }, new CombatRules(), new SeededRandom(1)) { Master = Plan() with { Who = master.Id, CallsKin = true }, Waves = new[] { new[] { kin } } };
        combat.Start();
        Assert.DoesNotContain(kin, combat.Combatants);
        Anger(combat, hero, master);
        Assert.Contains(kin, combat.Combatants);
        combat.DealDamage(hero, master, 99);
        Assert.False(combat.IsOver);
        combat.DealDamage(hero, kin, 99);
        Assert.Equal(CombatOutcome.Victory, combat.Outcome);
    }

    [Fact]
    public void KinNeverCalled_DoNotKeepTheFightGoing()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero), master = TestCards.Monster(new HexCoord(3, 0), hp: 10);
        Combatant kin = new(8, "Frelon", "hornet", Team.Monsters, 1, 5, 6, HexCoord.Zero, new[] { TestCards.Bite }, new SeededRandom(4), new AiProfile());
        var combat = new CombatSession(TestCards.OpenField(), new[] { hero, master }, new CombatRules(), new SeededRandom(1)) { Master = Plan() with { Who = master.Id, CallsKin = true }, Waves = new[] { new[] { kin } } };
        combat.Start();
        combat.DealDamage(hero, master, 99);
        Assert.Equal(CombatOutcome.Victory, combat.Outcome);
    }

    [Fact]
    public void Blow_IsAnnouncedAFullTurnAhead_AroundTheHero()
    {
        (CombatSession combat, Combatant hero, Combatant master) = Fight(Plan());
        int hp = hero.Hp;
        Rounds(combat, hero, master, 1);
        Assert.Empty(combat.Blow);
        combat.EndTurn(hero);

        Assert.Contains(hero.Position, combat.Blow);
        Assert.Equal(7, combat.Blow.Count);
        Assert.Equal(hp, hero.Hp);
        Assert.Equal(MonsterIntentKind.GreatBlow, MonsterBrain.Intent(combat, master).Kind);
        Assert.True(combat.BlowDamage(hero, hero.Position) > 0);
    }

    [Fact]
    public void Blow_HitsWhoeverStays_AndLeavesRubble()
    {
        (CombatSession combat, Combatant hero, Combatant master) = Fight(Plan());
        Rounds(combat, hero, master, 1);
        combat.EndTurn(hero);
        combat.EndTurn(master);
        int hp = hero.Hp;
        combat.EndTurn(hero);

        Assert.True(hero.Hp < hp);
        Assert.Empty(combat.Blow);
        Assert.NotEmpty(combat.Ground.CellsOf(GroundKind.Rubble));
    }

    [Fact]
    public void Blow_Dodged_LeavesTheMasterOutOfBreath()
    {
        (CombatSession combat, Combatant hero, Combatant master) = Fight(Plan());
        Rounds(combat, hero, master, 1);
        combat.EndTurn(hero);
        combat.EndTurn(master);
        int hp = hero.Hp;
        HexCoord safe = combat.ReachableCells(hero).Keys.First(c => !combat.Blow.Contains(c) && !combat.IsOccupied(c));
        Assert.True(combat.TryMove(hero, safe));
        combat.EndTurn(hero);

        Assert.Equal(hp, hero.Hp);
        Assert.True(master.DecisionPoints < master.BaseDecisionPoints);
    }

    [Fact]
    public void HalfLife_EnragesTheMaster_AndChangesTheRoom()
    {
        (CombatSession combat, Combatant hero, Combatant master) = Fight(Plan(GroundKind.Fire));
        var enraged = TestCards.Record<MasterEnragedEvent>(combat);
        master.Hp = 30;
        combat.EndTurn(hero);

        Assert.Single(enraged);
        Assert.True(combat.MasterEnraged);
        Assert.True(combat.Ground.CellsOf(GroundKind.Fire).Count > 10);
        Assert.False(combat.Burns(hero, hero.Position));
        Assert.All(combat.Blow, c => Assert.True(c.DistanceTo(master.Position) <= 2));
        combat.EndTurn(master);
        combat.EndTurn(hero);
        Assert.Single(enraged);
    }

    [Fact]
    public void Line_RunsThroughTheHeroToTheEdge()
    {
        (CombatSession combat, Combatant hero, Combatant master) = Fight(Plan(shape: BlowShape.Line) with { Reach = 0 });
        Rounds(combat, hero, master, 1);
        combat.EndTurn(hero);

        Assert.Contains(hero.Position, combat.Blow);
        Assert.Contains(new HexCoord(-5, 0), combat.Blow);
        Assert.DoesNotContain(new HexCoord(0, 1), combat.Blow);
        Assert.DoesNotContain(master.Position, combat.Blow);
    }

    [Fact]
    public void Preview_KeepsTheAnnouncedBlow()
    {
        (CombatSession combat, Combatant hero, Combatant master) = Fight(Plan());
        Rounds(combat, hero, master, 1);
        combat.EndTurn(hero);
        combat.EndTurn(master);

        CombatSession preview = combat.CreatePreview();
        Assert.Equal(combat.Blow, preview.Blow);
        Assert.Equal(combat.Digest(), preview.Digest());
    }

    [Fact]
    public void Allies_StepOutOfTheRedCells()
    {
        Combatant hero = TestCards.Hero(new HexCoord(0, 5));
        Combatant friend = new(7, "Ami", "friend", Team.Players, 1, 40, 8, HexCoord.Zero, new[] { TestCards.Strike }, new SeededRandom(3), new AiProfile());
        Combatant master = TestCards.Monster(new HexCoord(3, 0), hp: 60);
        var combat = new CombatSession(TestCards.OpenField(), new[] { hero, friend, master }, new CombatRules(), new SeededRandom(1)) { Master = Plan() with { Who = master.Id } };
        combat.Start();
        for (int i = 0; i < 2; i++)
        {
            combat.EndTurn(hero);
            combat.EndTurn(friend);
            if (i == 0)
            {
                combat.EndTurn(master);
            }
        }

        Assert.Contains(friend.Position, combat.Blow);
        combat.EndTurn(master);
        combat.EndTurn(hero);
        MonsterBrain.PlayTurn(combat, friend);

        Assert.True(friend.Position.DistanceTo(HexCoord.Zero) > 1);
    }
}
