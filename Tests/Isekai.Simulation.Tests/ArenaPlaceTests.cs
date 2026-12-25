using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.World;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>Chaque endroit a son terrain : taille, places de départ, obstacles.</summary>
public class ArenaPlaceTests
{
    private static readonly HexCell Grass = new(HexTerrain.Grass);
    private static readonly HexCell?[] Around = Enumerable.Repeat<HexCell?>(Grass, 6).ToArray();

    public static IEnumerable<object[]> Places() => Enum.GetValues<ArenaPlace>().Select(p => new object[] { p });

    private static (HexMap Arena, ArenaStarts Starts, int Radius) Fight(ArenaPlace place, int seed, int foes = 4, int allies = 2, HexCell?[]? around = null)
    {
        var random = new SeededRandom(seed);
        int radius = ArenaPlaces.Radius(place, foes + allies + 1, random);
        ArenaStarts starts = ArenaPlaces.Scatter((HexDirection)(seed % 6), 1 + (seed % 3), radius, foes, allies, seed % 4 == 0 ? 1 + (seed % 3) : null, seed % 2 == 0, random);
        HexMap map = CombatArenaGenerator.Generate(Grass, around ?? Around, radius, radius + 3, seed, starts.All.ToList(), place);
        return (map.Extract(HexCoord.Zero, radius), starts, radius);
    }

    [Theory]
    [MemberData(nameof(Places))]
    public void EveryPlace_LetsEveryoneMeet_AndFlee(ArenaPlace place)
    {
        for (int seed = 1; seed <= 150; seed++)
        {
            (HexMap arena, ArenaStarts starts, int radius) = Fight(place, seed);
            List<HexCoord> all = starts.All.ToList();

            Assert.Equal(7, all.Distinct().Count());
            Assert.All(all, c => Assert.True(arena.IsWalkable(c) && c.DistanceTo(HexCoord.Zero) < radius));
            Assert.All(all.Skip(1), c => Assert.NotNull(HexPathfinder.FindPath(arena, starts.Hero, c)));
            Assert.Contains(arena.BorderCells(), c => HexPathfinder.FindPath(arena, starts.Hero, c) is not null);
        }
    }

    [Fact]
    public void Starts_Vary_ButTheFoeStaysOnItsSide()
    {
        var heroes = new HashSet<HexCoord>();
        HexCoord east = HexCoord.Direction(HexDirection.East);
        for (int seed = 1; seed <= 60; seed++)
        {
            ArenaStarts starts = ArenaPlaces.Scatter(HexDirection.East, 2, 5, 3, 0, null, false, new SeededRandom(seed));
            HexCoord delta = starts.Monsters[0] - starts.Hero;
            heroes.Add(starts.Hero);

            Assert.InRange(starts.Hero.DistanceTo(starts.Monsters[0]), 5, 7);
            Assert.True((delta.Q * east.Q) + (delta.R * east.R) + (delta.S * east.S) > starts.Hero.DistanceTo(starts.Monsters[0]));
        }

        Assert.True(heroes.Count >= 6);
    }

    [Fact]
    public void Surprise_KeepsItsGap_AndNobodyElseStartsCloser()
    {
        for (int seed = 1; seed <= 60; seed++)
        {
            ArenaStarts starts = ArenaPlaces.Scatter(HexDirection.West, 1, 5, 4, 0, 3, true, new SeededRandom(seed));

            Assert.Equal(3, starts.Hero.DistanceTo(starts.Monsters[0]));
            Assert.All(starts.Monsters, m => Assert.True(m.DistanceTo(starts.Hero) >= 2));
        }
    }

    [Fact]
    public void Size_FollowsThePlace_AndTheCrowd()
    {
        double Average(ArenaPlace place, int fighters) => Enumerable.Range(1, 60).Average(s => ArenaPlaces.Radius(place, fighters, new SeededRandom(s)));

        Assert.True(Average(ArenaPlace.Cave, 3) < Average(ArenaPlace.Forest, 3));
        Assert.True(Average(ArenaPlace.Forest, 3) < Average(ArenaPlace.Plain, 3));
        Assert.True(Average(ArenaPlace.Cave, 10) > Average(ArenaPlace.Cave, 3));
        Assert.InRange(ArenaPlaces.Radius(ArenaPlace.Plain, 30, new SeededRandom(1)), ArenaPlaces.MinRadius, ArenaPlaces.MaxRadius);
    }

    [Fact]
    public void Obstacles_BelongToThePlace()
    {
        int Count(ArenaPlace place, Func<HexCell, bool> what) => Enumerable.Range(1, 40).Sum(seed => Fight(place, seed).Arena.Cells.Count(c => what(c.Value)));

        Assert.True(Count(ArenaPlace.Ruins, c => c.Feature == HexFeature.Wall) > 40 * 4);
        Assert.True(Count(ArenaPlace.Road, c => c.Terrain == HexTerrain.Path) > 40 * 10);
        Assert.True(Count(ArenaPlace.Road, c => c.Feature == HexFeature.Crate) > 0);
        Assert.True(Count(ArenaPlace.Hill, c => c.Height == 2) > 40 * 3);
        Assert.Equal(0, Count(ArenaPlace.Cave, c => c.Feature is HexFeature.Trees or HexFeature.Stump or HexFeature.Hill));
        Assert.Equal(0, Count(ArenaPlace.Vault, c => c.Feature is HexFeature.Trees or HexFeature.Stump or HexFeature.Hill));
        Assert.Equal(0, Count(ArenaPlace.Forest, c => c.Feature is HexFeature.Wall or HexFeature.Crate));
    }

    [Fact]
    public void Shore_TakesWaterOnTheLakeSideOnly()
    {
        HexCell?[] lake = Around.ToArray();
        lake[(int)HexDirection.East] = new HexCell(HexTerrain.Water);
        HexCoord east = HexCoord.Direction(HexDirection.East);

        Assert.Equal(ArenaPlace.Shore, ArenaPlaces.Of(Grass, lake, road: false, ruins: false));
        for (int seed = 1; seed <= 20; seed++)
        {
            List<HexCoord> water = Fight(ArenaPlace.Shore, seed, around: lake).Arena.Cells.Where(c => c.Value.Terrain == HexTerrain.Water).Select(c => c.Key).ToList();
            Assert.NotEmpty(water);
            Assert.All(water, c => Assert.True((c.Q * east.Q) + (c.R * east.R) + (c.S * east.S) > 0));
        }
    }

    [Fact]
    public void PlaceOf_PrefersWhatIsBuilt()
    {
        Assert.Equal(ArenaPlace.Ruins, ArenaPlaces.Of(new HexCell(HexTerrain.Grass, HexFeature.Trees), Around, road: true, ruins: true));
        Assert.Equal(ArenaPlace.Road, ArenaPlaces.Of(new HexCell(HexTerrain.Grass, HexFeature.Trees), Around, road: true, ruins: false));
        Assert.Equal(ArenaPlace.Forest, ArenaPlaces.Of(new HexCell(HexTerrain.Grass, HexFeature.Trees), Around, road: false, ruins: false));
        Assert.Equal(ArenaPlace.Plain, ArenaPlaces.Of(Grass, Around, road: false, ruins: false));
    }
}
