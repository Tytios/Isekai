using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Progression;
using Isekai.Simulation.World;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>Vie du monde : combats sans joueur, territoires, déplacements, ruines.</summary>
public class WorldLifeTests
{
    private static Combatant Fighter(int id, Team team, HexCoord cell, int hp, int level = 1)
        => new(id, $"C{id}", team == Team.Adventurers ? "adventurer" : "monster", team, level, hp, 10, cell, new[] { TestCards.Bite }, new SeededRandom(id), new AiProfile { SeeksContact = true });

    [Fact]
    public void Skirmish_IsPlayedToTheEnd_AndTheStrongerSideWins()
    {
        HexMap arena = WorldLife.SkirmishArena();
        IReadOnlyList<HexCoord> left = WorldLife.SkirmishStarts(0, 2);
        IReadOnlyList<HexCoord> right = WorldLife.SkirmishStarts(1, 1);
        var fighters = new[]
        {
            Fighter(1, Team.Adventurers, left[0], 40, level: 5),
            Fighter(2, Team.Adventurers, left[1], 40, level: 5),
            Fighter(3, Team.Monsters, right[0], 12),
        };

        SkirmishResult result = WorldLife.ResolveSkirmish(arena, fighters, new CombatRules(), new SeededRandom(7));

        Assert.Equal(Team.Adventurers, result.Winner);
        Assert.False(fighters[2].IsActive);
        Assert.True(fighters[0].IsActive || fighters[1].IsActive);
    }

    [Fact]
    public void MonstersOfTwoSpecies_FightAsTwoCamps()
    {
        HexMap arena = WorldLife.SkirmishArena();
        var wolf = Fighter(1, Team.Monsters, WorldLife.SkirmishStarts(0, 1)[0], 30, level: 3);
        var slime = Fighter(2, Team.Rivals, WorldLife.SkirmishStarts(1, 1)[0], 6);

        SkirmishResult result = WorldLife.ResolveSkirmish(arena, new[] { wolf, slime }, new CombatRules(), new SeededRandom(3));

        Assert.Equal(Team.Monsters, result.Winner);
        Assert.True(wolf.Hp <= 30);
        Assert.True(result.Rounds >= 1);
    }

    [Fact]
    public void SkirmishStarts_AreOnTheArena_AndApart()
    {
        IReadOnlyList<HexCoord> left = WorldLife.SkirmishStarts(0, 3);
        IReadOnlyList<HexCoord> right = WorldLife.SkirmishStarts(1, 3);

        Assert.Equal(3, left.Distinct().Count());
        Assert.All(left.Concat(right), c => Assert.True(c.DistanceTo(HexCoord.Zero) <= WorldLife.SkirmishArenaRadius));
        Assert.All(left, l => Assert.All(right, r => Assert.True(l.DistanceTo(r) >= 2)));
    }

    [Fact]
    public void TerritorialClash_NeedsTwoSpecies_SideBySide_OnAnotherOnesLand()
    {
        var wolfHome = new HexCoord(6, -6);
        var slimeHome = new HexCoord(0, 0);

        // Le slime s'est aventuré à côté du repaire des loups, et un loup est là.
        Assert.True(WorldLife.IsTerritorialClash("wolf", new HexCoord(5, -5), wolfHome, 2, "slime", new HexCoord(4, -5), slimeHome, 1));
        // Même espèce : pas de querelle.
        Assert.False(WorldLife.IsTerritorialClash("wolf", new HexCoord(5, -5), wolfHome, 2, "wolf", new HexCoord(4, -5), wolfHome, 2));
        // Pas côte à côte.
        Assert.False(WorldLife.IsTerritorialClash("wolf", new HexCoord(6, -5), wolfHome, 2, "slime", new HexCoord(4, -5), slimeHome, 1));
        // Côte à côte, mais loin des deux repaires : terrain neutre.
        Assert.False(WorldLife.IsTerritorialClash("wolf", new HexCoord(-3, 3), wolfHome, 2, "slime", new HexCoord(-4, 3), slimeHome, 1));
    }

    [Fact]
    public void StepToward_FollowsTheShortestPath_AroundOccupiedCells()
    {
        HexMap map = TestCards.OpenField();
        var occupied = new HashSet<HexCoord> { new(1, 0) };

        HexCoord? step = WorldLife.StepToward(map, HexCoord.Zero, new HexCoord(3, 0), occupied);

        Assert.NotNull(step);
        Assert.Equal(1, step.Value.DistanceTo(HexCoord.Zero));
        Assert.NotEqual(new HexCoord(1, 0), step.Value);
        Assert.Null(WorldLife.StepToward(map, new HexCoord(3, 0), new HexCoord(3, 0), occupied));
    }

    [Fact]
    public void Ruins_AreOnFreeGrass_FarFromEachOtherAndFromAvoidedCells()
    {
        HexMap map = TestCards.OpenField(8);
        var avoid = new[] { HexCoord.Zero, new HexCoord(3, 0) };

        IReadOnlyList<HexCoord> ruins = WorldLife.PlaceRuins(map, 4, 42, avoid);

        Assert.Equal(4, ruins.Count);
        Assert.All(ruins, r => Assert.All(avoid, a => Assert.True(r.DistanceTo(a) > 1)));
        Assert.All(ruins, r => Assert.All(ruins.Where(o => o != r), o => Assert.True(r.DistanceTo(o) >= 4)));
        Assert.Equal(ruins, WorldLife.PlaceRuins(map, 4, 42, avoid));
    }

    [Fact]
    public void LootTable_CanBeRolledWithoutACombat()
    {
        var inventory = new Inventory();
        var table = new[] { new LootDrop("ruins", "relic", 1f, 2, 2), new LootDrop("ruins", "gold", 0f) };

        IReadOnlyDictionary<string, int> gained = Loot.RollTable(table, inventory, new SeededRandom(1));

        Assert.Equal(2, gained["relic"]);
        Assert.False(gained.ContainsKey("gold"));
        Assert.Equal(2, inventory.Count("relic"));
    }
}
