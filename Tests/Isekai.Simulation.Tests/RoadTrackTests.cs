using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Town;
using Isekai.Simulation.World;
using Xunit;

namespace Isekai.Simulation.Tests;

public class RoadTrackTests
{
    private static readonly HexLayout Layout = new(10f);
    private static readonly RoadTrack Highway = new(new Vector2(-300, 0), new Vector2(300, 0), 2f, 1f, 160f);

    private static TerrainRelief Meadow(params RoadTrack[] roads) => new(_ => new HexCell(HexTerrain.Grass), Layout, 5, roads);

    /// <summary>La chaussée s'annonce par quelques pierres, puis devient continue ; loin de la ville, il n'y en a aucune.</summary>
    [Fact]
    public void Paving_ThickensTowardTheCity_AndStopsAtItsStreet()
    {
        TerrainRelief relief = Meadow(Highway);
        IReadOnlyList<Paver> pavers = Highway.Pave(relief, new Vector2(1.15f, 0.8f), 3, at => at.X > 250f);

        Assert.All(pavers, p => Assert.InRange(p.Position.X, 135f, 252f));
        Assert.All(pavers, p => Assert.True(MathF.Abs(relief.Sample(p.Position).Across) < 1.7f, $"pavé hors du chemin en {p.Position}"));
        Assert.True(pavers.Count(p => p.Position.X < 160f) * 3 < pavers.Count(p => p.Position.X is > 200f and < 225f));
        Assert.Equal(pavers, Highway.Pave(relief, new Vector2(1.15f, 0.8f), 3, at => at.X > 250f));
    }

    [Fact]
    public void OldRoads_AreFainter_ButNeverLost()
    {
        var old = new RoadTrack(Highway.From, Highway.To, 1.4f, 0.3f);
        TerrainRelief faded = Meadow(old), kept = Meadow(Highway);
        List<float> wear = Enumerable.Range(1, 99).Select(i => faded.Sample(faded.RoadPoint(old.From, old.To, i / 100f)).Road).ToList();

        Assert.All(wear, w => Assert.InRange(w, 0.2f, 0.9f));
        Assert.True(wear.Average() < 0.75f && wear.Max() - wear.Min() > 0.3f);
        Assert.True(Enumerable.Range(1, 99).All(i => kept.Sample(kept.RoadPoint(Highway.From, Highway.To, i / 100f)).Road > 0.8f));
    }

    /// <summary>Élargir ou paver une route ne change pas où l'on a le droit de bâtir : les parties commencées gardent leurs lieux.</summary>
    [Fact]
    public void BuildingGround_DoesNotDependOnHowFineTheRoadIs()
    {
        TerrainRelief plain = Meadow((Highway.From, Highway.To)), grand = Meadow(Highway);
        for (float x = -120f; x < 290f; x += 3.1f)
        {
            for (float y = -9f; y <= 9f; y += 1.3f)
            {
                Assert.Equal(plain.IsOnRoad(new Vector2(x, y)), grand.IsOnRoad(new Vector2(x, y)));
            }
        }

        Assert.True(grand.IsOnRoad(grand.RoadPoint(Highway.From, Highway.To, 0.5f)));
    }

    /// <summary>Le chemin arrive droit sur la porte, sans s'effacer sur le terrain plat autour du village ; dedans, il laisse la place aux rues.</summary>
    [Fact]
    public void Roads_LeadStraightToTheGate()
    {
        var village = new Clearing(new Vector2(300, 0), 30f, _ => 0f, at => Vector2.Distance(at, new Vector2(300, 0)) < 29f);
        var relief = new TerrainRelief(_ => new HexCell(HexTerrain.Grass), Layout, 5, new RoadTrack[] { (Highway.From, Highway.To) }, new[] { village });

        Assert.True(relief.Sample(new Vector2(269f, 0f)).Road > 0.95f);
        Assert.Equal(0f, relief.Sample(new Vector2(280f, 0f)).Road);
        Assert.Equal(0f, MathF.Abs(relief.Sample(new Vector2(269f, 0f)).Across), 0.05f);
    }
}
