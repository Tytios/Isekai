using System;
using System.Numerics;
using Isekai.Simulation.Hex;
using Isekai.Simulation.World;
using Xunit;

namespace Isekai.Simulation.Tests;

public class TerrainReliefTests
{
    private static readonly HexLayout Layout = new(10f);

    private static TerrainRelief World(int seed = 1234, params RoadTrack[] roads)
        => new(c => ProceduralTerrain.CellAt(c, seed), Layout, seed, roads);

    [Fact]
    public void Ground_HasNoStep_EvenAcrossCellBorders()
    {
        TerrainRelief relief = World();
        // Dix centimètres plus loin, le sol ne monte jamais de plus de vingt centimètres.
        for (float x = -120f; x < 120f; x += 0.1f)
        {
            float a = relief.HeightAt(new Vector2(x, 13.7f));
            float b = relief.HeightAt(new Vector2(x + 0.1f, 13.7f));
            Assert.True(MathF.Abs(a - b) < 0.2f, $"marche de {MathF.Abs(a - b)} m en x = {x}");
        }
    }

    [Fact]
    public void WaterCells_AreUnderTheSurface_AndMeadowsAbove()
    {
        var lake = new TerrainRelief(c => new HexCell(c.DistanceTo(HexCoord.Zero) <= 1 ? HexTerrain.Water : HexTerrain.Grass), Layout, 5);

        Assert.True(lake.HeightAt(Vector2.Zero) < TerrainRelief.WaterLevel);
        Assert.True(lake.HeightAt(Layout.HexToWorld(new HexCoord(4, 0))) > TerrainRelief.WaterLevel);
    }

    [Fact]
    public void Hills_RiseAboveTheMeadow()
    {
        var land = new TerrainRelief(c => new HexCell(HexTerrain.Grass, c == HexCoord.Zero ? HexFeature.Hill : HexFeature.None), Layout, 5);

        Assert.True(land.HeightAt(Vector2.Zero) > land.HeightAt(Layout.HexToWorld(new HexCoord(3, 0))) + 1f);
    }

    [Fact]
    public void Roads_AreNearTheirLine_AndNeverInWater()
    {
        var meadow = new TerrainRelief(_ => new HexCell(HexTerrain.Grass), Layout, 5, new RoadTrack[] { (new Vector2(-40, 0), new Vector2(40, 0)) });
        var lake = new TerrainRelief(_ => new HexCell(HexTerrain.Water), Layout, 5, new RoadTrack[] { (new Vector2(-40, 0), new Vector2(40, 0)) });

        float best = 0f;
        for (float y = -5f; y <= 5f; y += 0.25f)
        {
            best = MathF.Max(best, meadow.Sample(new Vector2(3f, y)).Road);
        }

        Assert.True(best > 0.9f);
        Assert.Equal(0f, meadow.Sample(new Vector2(0f, 30f)).Road);
        Assert.Equal(0f, lake.Sample(Vector2.Zero).Road);
        for (float t = 0f; t <= 1f; t += 0.1f)
        {
            Assert.True(meadow.Sample(meadow.RoadPoint(new Vector2(-40, 0), new Vector2(40, 0), t)).Road > 0.8f);
        }
    }

    /// <summary>Un objet voulu au bord d'un lac est reculé jusqu'au sec, sans bord au-dessus de l'eau.</summary>
    [Fact]
    public void WhatIsSetDown_NeverHangsOverWater()
    {
        for (int seed = 0; seed < 40; seed++)
        {
            var shore = new TerrainRelief(c => new HexCell(c.Q < 0 ? HexTerrain.Water : HexTerrain.Grass), Layout, seed);
            // Au milieu de la rive, l'emprise déborde ; on a de quoi reculer.
            Footing spot = shore.FindFooting(Vector2.Zero, 2.5f, 8f);
            Assert.True(spot.IsDry, $"graine {seed}");
            for (int i = 0; i < 36; i++)
            {
                float angle = MathF.Tau * i / 36f;
                float edge = shore.HeightAt(spot.Point + (new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * 2.5f));
                Assert.True(edge > TerrainRelief.WaterLevel);
                // Posé au plus bas du sol, aucun bord ne flotte à vue d'œil.
                Assert.True(spot.Height <= edge + 0.15f, $"graine {seed} : flotte de {spot.Height - edge} m");
            }
        }
    }

    [Fact]
    public void ASteepSlope_IsLeftForFlatterGround()
    {
        var hill = new TerrainRelief(c => new HexCell(HexTerrain.Grass, c == HexCoord.Zero ? HexFeature.Hill : HexFeature.None), Layout, 3);
        Vector2 slope = new(4.5f, 0f);
        Footing here = hill.FindFooting(slope, 2f, 0f), better = hill.FindFooting(slope, 2f, 8f);
        Assert.Equal(slope, here.Point);
        Assert.True(better.Drop < here.Drop * 0.6f);
        Assert.True(Vector2.Distance(better.Point, slope) <= 8.01f);
    }
}
