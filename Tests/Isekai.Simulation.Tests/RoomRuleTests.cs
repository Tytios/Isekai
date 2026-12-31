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

/// <summary>Les salles qui ont leur règle : l'eau qui monte, l'absence de lumière.</summary>
public class RoomRuleTests
{
    private static readonly CardDefinition Shot = new() { Id = "shot", Name = "Tir", Cost = 1, MinRange = 1, MaxRange = 9, Effects = new ICardEffect[] { new DamageEffect(1) } };

    private static HexMap Room(int radius = 4, params HexCoord[] braziers)
    {
        HexMap map = TestCards.OpenField(radius);
        foreach (HexCoord cell in HexCoord.Range(HexCoord.Zero, 1))
        {
            map[cell] = map[cell] with { Height = 1 };
        }

        foreach (HexCoord cell in braziers)
        {
            map[cell] = map[cell] with { Feature = HexFeature.Brazier };
        }

        return map;
    }

    private static CombatSession Fight(RoomRule rule, HexMap map, HexCoord hero, HexCoord monster)
    {
        var combat = new CombatSession(map, new[] { TestCards.Hero(hero, Shot, Shot, Shot), TestCards.Monster(monster, hp: 90) }, new CombatRules(), new SeededRandom(1)) { Rule = rule };
        combat.Start();
        return combat;
    }

    private static void Rounds(CombatSession combat, int count)
    {
        for (int i = 0; i < count * 2; i++)
        {
            combat.EndTurn(combat.Current!);
        }
    }

    [Theory]
    [InlineData(RoomRule.Rubble, GroundKind.Rubble)]
    [InlineData(RoomRule.Webs, GroundKind.Web)]
    public void ADressedRoom_HasItsGroundFromTheStart_AndKeepsIt(RoomRule rule, GroundKind kind)
    {
        CombatSession combat = Fight(rule, Room(), HexCoord.Zero, new HexCoord(1, 0));
        List<HexCoord> laid = combat.Ground.CellsOf(kind);
        Assert.InRange(laid.Count, 10, 35);
        Assert.DoesNotContain(HexCoord.Zero, laid);
        Rounds(combat, 6);
        Assert.Equal(laid, combat.Ground.CellsOf(kind));
    }

    [Fact]
    public void Embers_FallWhereTheyWereAnnounced_AndNeverTwiceRunning()
    {
        CombatSession combat = Fight(RoomRule.Embers, Room(), HexCoord.Zero, new HexCoord(1, 0));
        for (int round = 0; round < 4; round++)
        {
            List<HexCoord> announced = combat.NextEmbers().ToList();
            Assert.InRange(announced.Count, 2, 16);
            Assert.Equal(announced, combat.CreatePreview().NextEmbers());
            Rounds(combat, 1);
            Assert.Equal(announced, combat.Ground.CellsOf(GroundKind.Fire));
            Assert.Empty(combat.NextEmbers().Intersect(announced));
        }
    }

    [Fact]
    public void Water_IsAnnounced_ThenTakesTheEdge_AndSparesHighGround()
    {
        CombatSession combat = Fight(RoomRule.Tide, Room(), HexCoord.Zero, new HexCoord(1, 0));
        Assert.Empty(combat.NextFlood());
        Rounds(combat, 1);
        List<HexCoord> announced = combat.NextFlood().ToList();
        Assert.Equal(24, announced.Count);
        Assert.Empty(combat.Ground.Flooded);
        Rounds(combat, 1);
        Assert.Equal(announced.OrderBy(c => c.Q).ThenBy(c => c.R), combat.Ground.Flooded.OrderBy(c => c.Q).ThenBy(c => c.R));
        Assert.All(announced, c => Assert.False(combat.CanStand(c)));

        Rounds(combat, 6);
        Assert.Empty(combat.NextFlood());
        Assert.All(HexCoord.Range(HexCoord.Zero, 1), c => Assert.True(combat.CanStand(c)));
        Assert.DoesNotContain(combat.ReachableCells(combat.Current!).Keys, c => combat.Ground.Flooded.Contains(c));
    }

    [Fact]
    public void Water_NeverTrapsAnyone_ItThrowsThemAshore()
    {
        CombatSession combat = Fight(RoomRule.Tide, Room(), new HexCoord(0, 0), new HexCoord(4, 0));
        var swept = new List<Combatant>();
        combat.Events.Subscribe<SweptAwayEvent>(e => swept.Add(e.Combatant));
        Combatant monster = combat.Combatants[1];
        Rounds(combat, 2);
        Assert.Same(monster, Assert.Single(swept));
        Assert.True(combat.CanStand(monster.Position));
        Assert.Equal(3, monster.Position.DistanceTo(HexCoord.Zero));
        combat.EndTurn(combat.Current!);
        Assert.Equal(monster.BaseDecisionPoints - combat.Rules.SoakedDecisionPoints, monster.DecisionPoints);
    }

    [Fact]
    public void Push_IntoRisenWater_Soaks_AndIceMakesItWalkable()
    {
        CombatSession combat = Fight(RoomRule.Tide, Room(), new HexCoord(2, 0), new HexCoord(3, 0));
        Rounds(combat, 2);
        Combatant hero = combat.Combatants[0], monster = combat.Combatants[1];
        Assert.Equal(PushEnd.Water, combat.ForecastPush(hero.Position, monster, 2).End);
        Assert.True(combat.ChangeGround(new HexCoord(4, 0), GroundKind.Ice));
        Assert.True(combat.CanStand(new HexCoord(4, 0)));
        Assert.False(combat.CanBurn(new HexCoord(0, 4)));
        // L'aperçu a sa propre eau.
        Assert.Equal(combat.Ground.Flooded.Count, combat.CreatePreview().Ground.Flooded.Count);
    }

    [Fact]
    public void Monsters_LeaveTheEdge_BeforeTheWaterComes()
    {
        CombatSession combat = Fight(RoomRule.Tide, Room(5), HexCoord.Zero, new HexCoord(5, 0));
        bool swept = false;
        combat.Events.Subscribe<SweptAwayEvent>(_ => swept = true);
        for (int i = 0; i < 10; i++)
        {
            if (combat.Current!.Ai is null)
            {
                combat.EndTurn(combat.Current);
            }
            else
            {
                MonsterBrain.PlayTurn(combat, combat.Current);
            }
        }

        Assert.False(swept);
    }

    [Fact]
    public void Dark_HidesWhatIsFar_UntilABrazierOrAStrike()
    {
        var brazier = new HexCoord(1, 0);
        CombatSession combat = Fight(RoomRule.Dark, Room(5, brazier), new HexCoord(-2, 0), new HexCoord(4, 0));
        Combatant hero = combat.Combatants[0], monster = combat.Combatants[1];
        Assert.False(combat.IsSeen(monster));
        Assert.Empty(combat.ValidTargets(hero, hero.Cards.Hand[0]));
        Assert.False(combat.TryPlayCard(hero, hero.Cards.Hand[0], monster));
        // Lui, il voit.
        Assert.True(combat.IsSeen(hero));

        Assert.True(combat.TryMove(hero, new HexCoord(0, 0)));
        Assert.Contains(brazier, combat.LitBraziers);
        Assert.True(combat.IsSeen(monster));
        Assert.True(combat.TryPlayCard(hero, hero.Cards.Hand[0], monster));
    }

    [Fact]
    public void Dark_WhoStrikes_ShowsItself_UntilItsNextTurn()
    {
        var map = Room(5);
        var archer = new Combatant(2, "Archer", "archer", Team.Monsters, 1, 90, 10, new HexCoord(3, 0), new[] { Shot, Shot }, new SeededRandom(2), new AiProfile());
        var combat = new CombatSession(map, new[] { TestCards.Hero(new HexCoord(-2, 0), Shot), archer }, new CombatRules(), new SeededRandom(1)) { Rule = RoomRule.Dark };
        combat.Start();
        combat.EndTurn(combat.Current!);
        Assert.True(combat.TryPlayCard(archer, archer.Cards.Hand[0], combat.Combatants[0]));
        Assert.True(combat.IsSeen(archer));
        combat.EndTurn(archer);
        Assert.Contains(archer, combat.ValidTargets(combat.Combatants[0], combat.Combatants[0].Cards.Hand[0]));
        combat.EndTurn(combat.Current!);
        Assert.False(combat.IsSeen(archer));
    }

    [Fact]
    public void Sheet_CarriesTheRule()
    {
        HexMap map = Room(4, new HexCoord(2, 0));
        CombatSession host = Fight(RoomRule.Dark, map, HexCoord.Zero, new HexCoord(3, 0));
        FightSheet sheet = FightSheet.Of(host, map, 4, ArenaPlace.Mine, 1);
        Assert.Equal(RoomRule.Dark, sheet.Rule);
        Assert.Equal(HexFeature.Brazier, sheet.Display()[new HexCoord(2, 0)].Feature);
    }

    [Fact]
    public void Cistern_KeepsADryWayOut_AndMine_HasBraziers()
    {
        for (int seed = 1; seed <= 80; seed++)
        {
            var starts = new[] { new HexCoord(-2, 0), new HexCoord(2, 0) };
            HexMap Make(ArenaPlace place) => CombatArenaGenerator.Generate(new HexCell(HexTerrain.Grass), new HexCell?[6], 5, 8, seed, starts, place).Extract(HexCoord.Zero, 5);
            HexMap cistern = Make(ArenaPlace.Cistern);
            var dry = new HexMap();
            foreach ((HexCoord cell, HexCell content) in cistern.Cells.Where(c => c.Value.Height > 0))
            {
                dry[cell] = content;
            }

            Assert.Contains(cistern.BorderCells(), c => dry.Contains(c) && HexPathfinder.FindPath(dry, HexCoord.Zero, c) is not null);
            Assert.InRange(Make(ArenaPlace.Mine).Cells.Count(c => c.Value.Feature == HexFeature.Brazier), 2, 3);
        }
    }
}
