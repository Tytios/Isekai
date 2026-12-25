using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Living;
using Xunit;

namespace Isekai.Simulation.Tests;

public class DungeonTests
{
    private const double Day = 100;

    private static HexCell Ground(HexCoord c) => new((c.Q + (2 * c.R)) % 7 == 0 ? HexTerrain.Water : HexTerrain.Grass, (c.Q - c.R) % 5 == 0 ? HexFeature.Rock : HexFeature.None);

    [Fact]
    public void ChaqueDonjonEstASaDistanceEtAuSec()
    {
        int[] distances = { 5, 9, 12, 16 };
        for (int seed = 0; seed < 60; seed++)
        {
            IReadOnlyList<HexCoord> cells = Dungeons.Place(Ground, distances, seed, c => c.Q != 3);
            Assert.Equal(distances.Length, cells.Count);
            Assert.Equal(cells, Dungeons.Place(Ground, distances, seed, c => c.Q != 3));
            for (int i = 0; i < cells.Count; i++)
            {
                Assert.InRange(cells[i].DistanceTo(HexCoord.Zero), distances[i] - 3, distances[i] + 3);
                Assert.NotEqual(HexTerrain.Water, Ground(cells[i]).Terrain);
                Assert.NotEqual(3, cells[i].Q);
                Assert.All(cells.Take(i), c => Assert.True(c.DistanceTo(cells[i]) >= 4));
            }
        }
    }

    [Fact]
    public void SansPlaceOnNInsistePas() => Assert.Empty(Dungeons.Place(Ground, new[] { 5 }, 1, _ => false));

    [Fact]
    public void UneSalleVideeLeResteEtLeDonjonSeRepeupleBienPlusTard()
    {
        DungeonState state = new DungeonState("a").Clear(0, 3, 10).Clear(2, 3, 20);
        Assert.True(state.IsCleared(0));
        Assert.False(state.IsCleared(1));
        Assert.Null(state.EmptyAt);
        // Tant qu'il reste quelqu'un, le temps ne ramène personne.
        Assert.Equal(state, Dungeons.Refill(state, 1e6, Day));

        state = state.Clear(1, 3, 30) with { Looted = true };
        Assert.Equal(30, state.EmptyAt);
        Assert.Equal(state, Dungeons.Refill(state, 30 + (Dungeons.ReturnDays * Day) - 1, Day));
        Assert.Equal(new DungeonState("a", Times: 1), Dungeons.Refill(state, 30 + (Dungeons.ReturnDays * Day), Day));
    }

    [Fact]
    public void OnSEndurcitSansFinMaisPasTrop()
    {
        Assert.Equal(0, Dungeons.Hardening(0));
        Assert.Equal(Dungeons.MaxHardening, Dungeons.Hardening(50));
        Assert.True(Dungeons.Hoard(5, 0) > Dungeons.Hoard(5, 1));
        Assert.True(Dungeons.Hoard(12, 0) > Dungeons.Hoard(5, 0));
    }

    public static IEnumerable<object[]> Styles() => new[] { DenStyle.Camp, DenStyle.Nest, DenStyle.Garrison }.SelectMany(s => Enumerable.Range(Dungeons.MinRooms, Dungeons.MaxRooms - Dungeons.MinRooms + 1).Select(n => new object[] { s, n }));

    /// <summary>Quelle que soit la graine : rien ne se recoupe, on va au fond à pied, chacun tient sur un sol libre.</summary>
    [Theory]
    [MemberData(nameof(Styles))]
    public void OnTraverseToutDonjon(DenStyle style, int count)
    {
        for (int seed = 0; seed < 25; seed++)
        {
            var random = new SeededRandom(seed);
            List<int> crowds = Enumerable.Range(0, count).Select(_ => random.Next(0, DenPlan.MaxPosts + 1)).ToList();
            crowds[^1] = Math.Max(1, crowds[^1]);
            DenPlan plan = DenPlan.Dungeon(seed, "a", style, crowds);
            Assert.Equal(count, plan.Rooms.Count);
            Assert.Equal(crowds, plan.Rooms.Select(r => r.Guards.Count));
            Assert.True(plan.Rooms[^1].Lair);
            Assert.All(plan.Pieces, p => Assert.StartsWith(style == DenStyle.Garrison ? "vault_" : "den_", p.Model));
            Assert.All(plan.Rooms.SelectMany(r => r.Guards), g => Assert.True(plan.IsWalkable(g.At), $"graine {seed} : un occupant dans un mur, {g.At}"));
            Assert.All(plan.Rooms.SelectMany(r => r.Guards), g => Assert.Contains(g.Task, new[] { DenTask.Idle, DenTask.Watch }));

            var rooms = plan.Rooms.Select(r => (r.Center, r.Radius)).Prepend((Vector2.Zero, 4.5f)).ToList();
            for (int i = 0; i < rooms.Count; i++)
            {
                for (int j = i + 1; j < rooms.Count; j++)
                {
                    Assert.True(Vector2.Distance(rooms[i].Item1, rooms[j].Item1) > rooms[i].Item2 + rooms[j].Item2, $"graine {seed} : salles {i} et {j}");
                }
            }

            Vector2 at = plan.Entrance;
            foreach (DenPiece piece in plan.Pieces.Skip(1).Append(new DenPiece("fin", plan.Rooms[^1].Center, 0)))
            {
                for (int i = 0; i < 400 && Vector2.Distance(at, piece.At) > 1.2f; i++)
                {
                    at = plan.Step(at, Vector2.Normalize(piece.At - at) * 0.1f);
                }

                Assert.True(Vector2.Distance(at, piece.At) <= 1.2f, $"graine {seed} : bloqué avant {piece.Model}");
            }

            Assert.Contains(Enumerable.Range(0, 24), i => plan.IsWalkable(plan.Chest + (new Vector2(MathF.Cos(i * 0.26f), MathF.Sin(i * 0.26f)) * 1.3f)));
        }
    }
}
