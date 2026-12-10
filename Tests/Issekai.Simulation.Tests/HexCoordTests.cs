using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Issekai.Simulation.Hex;
using Xunit;

namespace Issekai.Simulation.Tests;

public class HexCoordTests
{
    [Fact]
    public void S_coordinate_keeps_cube_constraint()
    {
        var hex = new HexCoord(3, -5);
        Assert.Equal(0, hex.Q + hex.R + hex.S);
    }

    [Fact]
    public void Every_neighbor_is_at_distance_one()
    {
        var center = new HexCoord(2, -1);
        List<HexCoord> neighbors = center.Neighbors().ToList();

        Assert.Equal(6, neighbors.Count);
        Assert.Equal(6, neighbors.Distinct().Count());
        Assert.All(neighbors, n => Assert.Equal(1, center.DistanceTo(n)));
    }

    [Theory]
    [InlineData(0, 0, 0, 0, 0)]
    [InlineData(0, 0, 3, 0, 3)]
    [InlineData(0, 0, 2, -5, 5)]
    [InlineData(-2, 1, 1, 1, 3)]
    public void Distance_matches_expected(int q1, int r1, int q2, int r2, int expected)
    {
        Assert.Equal(expected, HexCoord.Distance(new HexCoord(q1, r1), new HexCoord(q2, r2)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(4)]
    public void Range_contains_expected_count_and_stays_within_radius(int radius)
    {
        var center = new HexCoord(1, 1);
        List<HexCoord> cells = HexCoord.Range(center, radius).ToList();

        Assert.Equal(3 * radius * radius + 3 * radius + 1, cells.Count);
        Assert.Equal(cells.Count, cells.Distinct().Count());
        Assert.All(cells, c => Assert.True(center.DistanceTo(c) <= radius));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void Ring_cells_are_exactly_at_radius(int radius)
    {
        var center = new HexCoord(-1, 2);
        List<HexCoord> ring = HexCoord.Ring(center, radius).ToList();

        Assert.Equal(6 * radius, ring.Count);
        Assert.Equal(ring.Count, ring.Distinct().Count());
        Assert.All(ring, c => Assert.Equal(radius, center.DistanceTo(c)));
    }

    [Fact]
    public void Layout_round_trips_cell_centers()
    {
        HexLayout layout = HexLayout.Standard;
        foreach (HexCoord hex in HexCoord.Range(HexCoord.Zero, 6))
        {
            Vector2 world = layout.HexToWorld(hex);
            Assert.Equal(hex, layout.WorldToHex(world));
        }
    }

    [Fact]
    public void Layout_uses_project_tile_width_between_east_neighbors()
    {
        HexLayout layout = HexLayout.Standard;
        Vector2 a = layout.HexToWorld(HexCoord.Zero);
        Vector2 b = layout.HexToWorld(HexCoord.Zero.Neighbor(HexDirection.East));

        // Deux tuiles voisines est-ouest sont séparées d'exactement une largeur de tuile.
        Assert.Equal(HexLayout.StandardTileWidth, Vector2.Distance(a, b), 4);
    }

    [Fact]
    public void Point_near_tile_edge_stays_in_that_tile()
    {
        HexLayout layout = HexLayout.Standard;
        var hex = new HexCoord(2, -1);
        Vector2 center = layout.HexToWorld(hex);

        // Un point à 90 % de la demi-largeur vers l'est reste dans la tuile.
        Vector2 nearEdge = center + new Vector2(layout.TileWidth / 2f * 0.9f, 0f);
        Assert.Equal(hex, layout.WorldToHex(nearEdge));
    }
}
