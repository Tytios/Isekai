using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Hex;
using Isekai.Simulation.World;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>Monde en chunks : chargement autour du héros, génération reproductible.</summary>
public class ChunkedWorldTests
{
    private static ChunkedWorld NewWorld(int seed = 42) => new(seed, 9, 10, 1, new[] { HexCoord.Zero, new HexCoord(30, 0) });

    [Fact]
    public void Refresh_LoadsTheBlockAroundTheHero_AndUnloadsWhatIsLeftBehind()
    {
        ChunkedWorld world = NewWorld();
        var (added, removed) = world.Refresh(HexCoord.Zero);
        Assert.Equal(9, added.Count);
        Assert.Empty(removed);
        Assert.Equal(900, world.Map.Count);

        (added, removed) = world.Refresh(new HexCoord(10, 0));
        Assert.Equal(3, added.Count);
        Assert.Equal(3, removed.Count);
        Assert.Equal(900, world.Map.Count);
        Assert.False(world.Map.Contains(new HexCoord(-11, 0)));
    }

    [Fact]
    public void Terrain_IsTheSameAfterReloading_AndKeepsTheHandmadeCore()
    {
        ChunkedWorld world = NewWorld();
        world.Refresh(new HexCoord(40, 40));
        var far = world.Map.Cells.ToDictionary(c => c.Key, c => c.Value);
        world.Refresh(HexCoord.Zero);
        world.Refresh(new HexCoord(40, 40));

        Assert.All(far, kv => Assert.Equal(kv.Value, world.Map[kv.Key]));
        Assert.Equal(SandboxWorldGenerator.Generate(9, 42, HexCoord.Range(HexCoord.Zero, 1).Concat(HexCoord.Range(new HexCoord(30, 0), 1)).ToArray())[new HexCoord(3, -4)], world.CellAt(new HexCoord(3, -4)));
        Assert.Equal(new HexCell(HexTerrain.Grass), world.CellAt(new HexCoord(30, 0)));
    }

    [Fact]
    public void Terrain_HasForestsLakesAndPlains()
    {
        ChunkedWorld world = NewWorld(7);
        var cells = Enumerable.Range(0, 60).SelectMany(q => Enumerable.Range(20, 60).Select(r => world.CellAt(new HexCoord(q, r)))).ToList();
        Assert.Contains(cells, c => c.Terrain == HexTerrain.Water);
        Assert.Contains(cells, c => c.Feature == HexFeature.Trees);
        Assert.True(cells.Count(c => c.Terrain == HexTerrain.Grass && c.Feature == HexFeature.None) > cells.Count / 3);
    }

    [Fact]
    public void Lairs_AreReproducible_OnLand_AndStrongerFarAway()
    {
        ChunkedWorld world = NewWorld();
        var chunks = Enumerable.Range(2, 8).Select(i => new ChunkCoord(i, i)).ToList();
        var lairs = chunks.SelectMany(c => world.LairsIn(c, 3)).ToList();

        Assert.NotEmpty(lairs);
        Assert.Equal(lairs, chunks.SelectMany(c => world.LairsIn(c, 3)).ToList());
        Assert.All(lairs, l => Assert.NotEqual(HexTerrain.Water, world.CellAt(l.Cell).Terrain));
        Assert.All(lairs, l => Assert.InRange(l.Species, 0, 2));
        Assert.True(lairs.Max(l => l.LevelBonus) > lairs.Min(l => l.LevelBonus));
        Assert.Empty(world.LairsIn(new ChunkCoord(-1, 0), 3));
    }
}

/// <summary>Partie à deux : les chunks des deux héros restent chargés.</summary>
public class ChunkedWorldCoopTests
{
    [Fact]
    public void Refresh_KeepsBothHeroesSurroundingsLoaded()
    {
        var world = new ChunkedWorld(1, 9, 10, 1, new[] { HexCoord.Zero });
        world.Refresh(new[] { HexCoord.Zero, new HexCoord(-60, 0) });

        Assert.Equal(18, world.Loaded.Count);
        Assert.True(world.Map.Contains(new HexCoord(-60, 0)));
        Assert.True(world.Map.Contains(HexCoord.Zero));
    }

    [Fact]
    public void ThePerilousRoad_StaysDry_AndItsZonesAreWorseThanTheirSurroundings()
    {
        List<HexCoord> road = Enumerable.Range(10, 50).Select(q => new HexCoord(q, 0)).ToList();
        var peril = new PerilZone("Bois", new HexCoord(30, 0), 6, HexFeature.Trees, 3);
        var calm = new ChunkedWorld(5, 9, 10, 1, new[] { HexCoord.Zero }, road);
        var grim = new ChunkedWorld(5, 9, 10, 1, new[] { HexCoord.Zero }, road, new[] { peril });

        Assert.All(road, c => Assert.Equal(new HexCell(HexTerrain.Grass), grim.CellAt(c)));
        List<HexCoord> land = HexCoord.Range(peril.Center, peril.Radius).Where(c => grim.CellAt(c).Terrain == HexTerrain.Grass).ToList();
        Assert.True(land.Count(c => grim.CellAt(c).Feature == HexFeature.Trees) > land.Count * 0.5);

        List<GeneratedLair> Lairs(ChunkedWorld world) => ChunkCoord.Of(peril.Center, 10).Around(1).SelectMany(c => world.LairsIn(c, 8)).ToList();
        Assert.True(Lairs(grim).Count > Lairs(calm).Count);
        Assert.DoesNotContain(Lairs(grim), l => road.Contains(l.Cell));
        Assert.All(Lairs(grim).Where(l => peril.Holds(l.Cell)), l => Assert.Equal(((l.Cell.DistanceTo(HexCoord.Zero) - 9) / 12) + 3, l.LevelBonus));
        // Loin de la route, rien n'a changé.
        Assert.Equal(calm.CellAt(new HexCoord(0, 40)), grim.CellAt(new HexCoord(0, 40)));
    }
}
