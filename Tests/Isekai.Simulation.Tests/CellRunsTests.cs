using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Saves;
using Isekai.Simulation.World;
using Xunit;

namespace Isekai.Simulation.Tests;

public class CellRunsTests
{
    [Fact]
    public void ExploredCells_SurviveASave_InFewCharacters()
    {
        var cells = HexCoord.Range(new HexCoord(-7, 12), 30).Append(new HexCoord(-90, -4)).ToHashSet();
        SaveGame save = SaveCodec.FromJson(SaveCodec.ToJson(new SaveGame { World = new WorldSave { Explored = CellRuns.Encode(cells) } }))!;
        Assert.Equal(cells, CellRuns.Decode(save.World.Explored).ToHashSet());
        Assert.True(save.World.Explored.Sum(l => l.Length) < cells.Count);
    }

    [Fact]
    public void DamagedLines_AreIgnored()
        => Assert.Equal(new[] { new HexCoord(2, -1) }, CellRuns.Decode(new[] { "", "x:1", "3", "2:-1 ? 5_a", "4:0_99999999" }));

    [Fact]
    public void RememberedCells_AreExplored_EvenWhenTheirChunkIsNotLoaded()
    {
        var fog = new FogOfWar(new HexMap());
        fog.Remember(new List<HexCoord> { new(50, 50) });
        Assert.Equal(CellVisibility.Explored, fog.StateOf(new HexCoord(50, 50)));
        Assert.False(fog.IsVisible(new HexCoord(50, 50)));
    }
}
