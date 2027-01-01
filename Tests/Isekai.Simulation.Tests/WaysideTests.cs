using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Isekai.Simulation.Hex;
using Isekai.Simulation.World;
using Xunit;

namespace Isekai.Simulation.Tests;

public class WaysideTests
{
    private static readonly HexCoord[] Row = { new(30, 0), new(2, 0), new(4, 0), new(15, 0), new(16, 0) };

    [Fact]
    public void Thinning_KeepsTheNearestThenTheFarthestApart()
    {
        (IReadOnlyList<HexCoord> kept, IReadOnlyList<HexCoord> freed) = Wayside.Thin(Row, 3);

        Assert.Equal(new HexCoord[] { new(2, 0), new(30, 0), new(16, 0) }, kept);
        Assert.Equal(Row.Length, kept.Concat(freed).Distinct().Count());
        Assert.Empty(Wayside.Thin(Row, 9).Freed);
    }

    [Fact]
    public void Passages_LinkTheFarthestPlaces_AndNeverNeighbours()
    {
        IReadOnlyList<(HexCoord A, HexCoord B)> pairs = Wayside.Pair(Row, 10);

        Assert.Equal(2, pairs.Count);
        Assert.Equal(28, pairs[0].A.DistanceTo(pairs[0].B));
        Assert.Empty(Wayside.Pair(new HexCoord[] { new(0, 0), new(3, 0) }, 10));
    }

    [Fact]
    public void Mound_StandsOnTheWayIn_AndHidesWhatIsBehind()
    {
        Vector2 place = new(100f, 0f), from = new(0f, 0f);
        Mound mound = Assert.NotNull(Wayside.Screen(place, from, _ => true));

        Assert.InRange(mound.Center.X, 75f, 81f);
        Assert.Equal(mound.Height, mound.At(mound.Center), 3);
        Assert.Equal(0f, mound.At(place));
        // Le porche (2 m) disparaît derrière la butte ; le signe (22 m) dépasse.
        Assert.False(Wayside.Sees(from, 2f, place, 2f, mound.At));
        Assert.True(Wayside.Sees(from, 2f, place, 22f, mound.At));
        // Du sommet, tout se découvre.
        Assert.True(Wayside.Sees(mound.Center, mound.Height + 2f, place, 2f, mound.At));
        Assert.Null(Wayside.Screen(place, from, _ => false));
    }

    [Fact]
    public void Mounds_RaiseTheRelief()
    {
        var relief = new TerrainRelief(_ => new HexCell(HexTerrain.Grass), HexLayout.Standard, 1);
        float before = relief.HeightAt(Vector2.Zero);
        relief.Mounds = new[] { new Mound(Vector2.Zero, 12f, 5f) };

        Assert.Equal(before + 5f, relief.HeightAt(Vector2.Zero), 2);
    }

    [Fact]
    public void FromAHill_TreesNoLongerHideTheView()
    {
        var map = new HexMap();
        foreach (HexCoord cell in HexCoord.Range(HexCoord.Zero, 5))
        {
            map[cell] = new HexCell(HexTerrain.Grass, cell.DistanceTo(HexCoord.Zero) == 1 ? HexFeature.Trees : HexFeature.None);
        }

        var fog = new FogOfWar(map);
        var far = new HexCoord(4, 0);
        fog.Update(HexCoord.Zero, 5);
        Assert.False(fog.IsVisible(far));
        fog.Update(HexCoord.Zero, 5, above: true, hidden: new HashSet<HexCoord> { new(0, 4) });
        Assert.True(fog.IsVisible(far));
        Assert.Equal(CellVisibility.Unexplored, fog.StateOf(new HexCoord(0, 4)));
    }
}
