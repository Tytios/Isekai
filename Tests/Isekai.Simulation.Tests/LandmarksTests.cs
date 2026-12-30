using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Hex;
using Isekai.Simulation.World;
using Xunit;

namespace Isekai.Simulation.Tests;

public class LandmarksTests
{
    private static readonly HexCoord[] Regions = { HexCoord.Zero, new(12, 0), new(-14, 9) };

    [Fact]
    public void Place_GivesEveryRegionOne_ApartAndNearIt()
    {
        IReadOnlyList<(int Region, HexCoord Cell)> marks = Landmarks.Place(Regions, _ => new HexCell(HexTerrain.Grass), 5, _ => true);

        Assert.Equal(new[] { 0, 1, 2 }, marks.Select(m => m.Region));
        Assert.All(marks, m => Assert.InRange(Regions[m.Region].DistanceTo(m.Cell), Landmarks.Near, Landmarks.Far));
        Assert.All(marks, m => Assert.All(marks.Where(o => o != m), o => Assert.True(o.Cell.DistanceTo(m.Cell) >= Landmarks.Apart)));
        Assert.Equal(marks, Landmarks.Place(Regions, _ => new HexCell(HexTerrain.Grass), 5, _ => true));
    }

    [Fact]
    public void Place_AvoidsWaterAndForbiddenCells()
    {
        IReadOnlyList<(int Region, HexCoord Cell)> marks = Landmarks.Place(Regions, c => new HexCell(c.Q > 3 ? HexTerrain.Water : HexTerrain.Grass), 5, c => c.R < 0);

        Assert.All(marks, m => Assert.True(m.Cell.Q < 3 && m.Cell.R < 0));
        Assert.DoesNotContain(marks, m => m.Region == 1 && m.Cell.Q > 3);
        Assert.Empty(Landmarks.Place(Regions, _ => new HexCell(HexTerrain.Water), 5, _ => true));
    }
}
