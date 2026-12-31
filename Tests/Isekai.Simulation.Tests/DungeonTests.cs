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
    public void Ressorti_avant_le_maitre_tout_se_remplit_vite()
    {
        DungeonState state = new DungeonState("a", Population: 4).Clear(0, 3, 10).Spend(0).Unguard(0) with { Population = 2 };
        Assert.Equal(state, Dungeons.Regroup(state, 7, 1e6, Day));

        state = Dungeons.Leave(state, 3, 100);
        Assert.Equal(state, Dungeons.Regroup(state, 7, 100 + (Dungeons.RegroupDays * Day) - 1, Day));
        DungeonState back = Dungeons.Regroup(state, 7, 100 + (Dungeons.RegroupDays * Day), Day);
        Assert.False(back.IsCleared(0));
        Assert.Equal(7, back.Population);
        // Le gardien revient ; ce qu'il gardait a déjà été pris.
        Assert.True(back.IsSpent(0));
        Assert.False(back.IsUnguarded(0));
        Assert.Null(back.LeftAt);
    }

    [Fact]
    public void Le_maitre_battu_le_donjon_est_fini_meme_par_la_seconde_route()
    {
        DungeonState state = Dungeons.Leave(new DungeonState("a", Population: 4).Clear(2, 3, 10), 3, 50);
        Assert.Equal(50, state.EmptyAt);
        Assert.Equal(0, state.Population);
        Assert.Equal(state, Dungeons.Regroup(state, 7, 1e6, Day));
    }

    [Fact]
    public void Ce_qui_est_acquis_ne_se_perd_plus()
    {
        var outing = new Outing(1, new Dictionary<string, int> { ["a"] = 1 }, 10);
        var bag = new Dictionary<string, int> { ["a"] = 5 };
        Assert.Equal(4, outing.Haul(bag)["a"]);
        outing.Secure(bag, 60);
        Assert.Empty(outing.Haul(bag));
        Assert.Equal(0, outing.Lost(bag, 60, _ => false).Copper);
    }

    [Fact]
    public void OnSEndurcitSansFinMaisPasTrop()
    {
        Assert.Equal(0, Dungeons.Hardening(0));
        Assert.Equal(Dungeons.MaxHardening, Dungeons.Hardening(50));
        Assert.True(Dungeons.Hoard(5, 0) > Dungeons.Hoard(5, 1));
        Assert.True(Dungeons.Hoard(12, 0) > Dungeons.Hoard(5, 0));
    }

    public static IEnumerable<object[]> Styles() => new[] { DenStyle.Camp, DenStyle.Nest, DenStyle.Garrison, DenStyle.Cistern, DenStyle.Quarry }.SelectMany(s => Enumerable.Range(Dungeons.MinRooms, Dungeons.MaxRooms - Dungeons.MinRooms + 1).Select(n => new object[] { s, n }));

    /// <summary>Remplit le sol de proche en proche : peut-on aller de l'un à l'autre à pied ?</summary>
    private static bool Reaches(DenPlan plan, Vector2 from, Vector2 to, float reach)
    {
        const float cell = 0.4f;
        var seen = new HashSet<(int, int)> { (0, 0) };
        var next = new Queue<(int X, int Y)>(seen);
        while (next.TryDequeue(out (int X, int Y) at))
        {
            if (Vector2.Distance(from + (new Vector2(at.X, at.Y) * cell), to) <= reach)
            {
                return true;
            }

            foreach ((int x, int y) in new[] { (at.X + 1, at.Y), (at.X - 1, at.Y), (at.X, at.Y + 1), (at.X, at.Y - 1) })
            {
                if (plan.IsWalkable(from + (new Vector2(x, y) * cell)) && seen.Add((x, y)))
                {
                    next.Enqueue((x, y));
                }
            }
        }

        return false;
    }

    [Fact]
    public void Sides_AlwaysHideAChest_NeverTwiceTheSame_AndChangeWithTheTenants()
    {
        for (int seed = 0; seed < 60; seed++)
        {
            foreach (int rooms in new[] { 3, 4, 5, 6 })
            {
                List<DenSide> sides = Dungeons.Sides(seed, rooms, new DungeonState("a"));
                Assert.Single(sides, s => s.Kind == DenSideKind.Cache);
                Assert.Equal(sides.Count, sides.Select(s => s.Kind).Distinct().Count());
                Assert.DoesNotContain(sides, s => s.Kind == DenSideKind.Crawl && s.Before == rooms - 1);
                // On ne traverse jamais un donjon en ligne droite.
                Assert.Contains(sides, s => s.Loop);
                List<DenSide> secret = Dungeons.Sides(seed, rooms, new DungeonState("a"), secret: true);
                Assert.Single(secret, s => s is { Kind: DenSideKind.Crawl, Loop: true, Guards: > 0 });
                Assert.Single(secret, s => s.Kind == DenSideKind.Cache);
                Assert.Equal(sides, Dungeons.Sides(seed, rooms, new DungeonState("a")));
            }
        }

        Assert.Contains(Enumerable.Range(1, 6), t => !Dungeons.Sides(3, 5, new DungeonState("a", Times: t)).SequenceEqual(Dungeons.Sides(3, 5, new DungeonState("a"))));
    }

    /// <summary>Un étage d'expédition se traverse par une salle ou par l'autre, quels que soient ses murs.</summary>
    [Fact]
    public void EveryFloor_HasTwoWays()
    {
        for (int depth = 1; depth <= 5; depth++)
        {
            foreach (OutingWay way in Enum.GetValues<OutingWay>())
            {
                DenPlan plan = DenPlan.Dungeon(7, $"f{depth}", Outings.StyleOf(way), Outings.Crowds(way, 2), Outings.Sides(depth));
                DenNook nook = Assert.Single(plan.Nooks);
                Assert.True(nook.Side.Loop && nook.Room.Guards.Count > 0);
                Assert.True(Reaches(plan, plan.Entrance, nook.Spot, 1.8f) && Reaches(plan, plan.Entrance, plan.Rooms[^1].Center, 0.5f));
            }
        }
    }

    /// <summary>Le chemin d'un garde : tout droit dans une salle, aux coins dans les couloirs, jamais dans un mur ni trop loin.</summary>
    [Fact]
    public void Route_FollowsTheCorridors()
    {
        DenPlan plan = DenPlan.Dungeon(3, "a", DenStyle.Camp, new[] { 2, 2, 2 }, Dungeons.Sides(3, 3, new DungeonState("a")));
        IReadOnlyList<Vector2> way = plan.Route(plan.Rooms[0].Center, plan.Rooms[1].Center);
        Assert.Equal(plan.Rooms[1].Center, way[^1]);
        Vector2 from = plan.Rooms[0].Center;
        foreach (Vector2 to in way)
        {
            for (int i = 0; i <= 20; i++)
            {
                Assert.True(plan.IsWalkable(Vector2.Lerp(from, to, i / 20f)));
            }

            from = to;
        }

        Assert.Empty(plan.Route(plan.Rooms[0].Center, plan.Rooms[2].Center, 8f));
        Assert.Empty(plan.Route(plan.Rooms[0].Center, plan.Rooms[0].Center + new Vector2(500, 0)));
    }

    /// <summary>Au fil des descentes, on croise de tout : aucune sorte de recoin n'est oubliée par le hasard.</summary>
    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void Sides_ShowEveryKind_OverTime(int rooms)
    {
        foreach (int seed in new[] { 1, 1234, 987654 })
        {
            Dictionary<DenSideKind, int> met = Enumerable.Range(0, 200).SelectMany(t => Dungeons.Sides(seed, rooms, new DungeonState("puits_fileuses", Times: t))).GroupBy(s => s.Kind).ToDictionary(g => g.Key, g => g.Count());
            Assert.True(met.Count == 4 && met.Values.All(n => n > 15), $"graine {seed} : {string.Join(", ", met)}");
        }
    }

    [Fact]
    public void Sides_RememberWhatWasDone_UntilOthersMoveIn()
    {
        var fresh = new DungeonState("a");
        int cache = Dungeons.Sides(1, 4, fresh).FindIndex(s => s.Kind == DenSideKind.Cache);
        DungeonState state = fresh.Unguard(cache);
        Assert.Equal((true, false), (state.IsUnguarded(cache), state.IsSpent(cache)));
        Assert.Equal(0, Dungeons.Sides(1, 4, state)[cache].Guards);
        state = state.Spend(cache) with { EmptyAt = 0 };
        Assert.True(state.IsSpent(cache));
        Assert.Equal(0, Dungeons.Refill(state, 1e9, 100).Sides);
    }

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
            List<DenSide> sides = Dungeons.Sides(seed, count, new DungeonState("a"));
            DenPlan plan = DenPlan.Dungeon(seed, "a", style, crowds, sides);
            Assert.Equal(count, plan.Rooms.Count);
            Assert.Equal(crowds, plan.Rooms.Select(r => r.Guards.Count));
            Assert.True(plan.Rooms[^1].Lair);
            // Une salle qu'on ne pourrait pas éclairer resterait noire pour toujours.
            Assert.Equal(style == DenStyle.Quarry ? count + sides.Count(s => s.Loop) : 0, plan.Props.Count(p => p.Model == DenPlan.Brazier));
            Assert.All(plan.Pieces, p => Assert.StartsWith(style is DenStyle.Garrison or DenStyle.Cistern ? "vault_" : "den_", p.Model));
            Assert.All(plan.Rooms.SelectMany(r => r.Guards), g => Assert.True(plan.IsWalkable(g.At), $"graine {seed} : un occupant dans un mur, {g.At}"));
            Assert.All(plan.Rooms.SelectMany(r => r.Guards), g => Assert.Contains(g.Task, new[] { DenTask.Idle, DenTask.Watch }));

            var rooms = plan.Rooms.Concat(plan.Nooks.Select(n => n.Room)).Select(r => (r.Center, r.Radius)).Prepend((Vector2.Zero, 4.5f)).ToList();
            for (int i = 0; i < rooms.Count; i++)
            {
                for (int j = i + 1; j < rooms.Count; j++)
                {
                    Assert.True(Vector2.Distance(rooms[i].Item1, rooms[j].Item1) > rooms[i].Item2 + rooms[j].Item2, $"graine {seed} : salles {i} et {j}");
                }
            }

            Vector2 at = plan.Entrance;
            foreach (DenPiece piece in plan.Pieces.Skip(1).Where(p => !p.Model.EndsWith("nook", StringComparison.Ordinal) && !p.Model.Contains("corner", StringComparison.Ordinal) && plan.Nooks.All(n => n.Room.Center != p.At)).Append(new DenPiece("fin", plan.Rooms[^1].Center, 0)))
            {
                for (int i = 0; i < 400 && Vector2.Distance(at, piece.At) > 1.2f; i++)
                {
                    at = plan.Step(at, Vector2.Normalize(piece.At - at) * 0.1f);
                }

                Assert.True(Vector2.Distance(at, piece.At) <= 1.2f, $"graine {seed} : bloqué avant {piece.Model}");
            }

            Assert.Equal(sides, plan.Nooks.Select(n => n.Side));
            foreach (DenNook nook in plan.Nooks)
            {
                Assert.All(nook.Room.Guards, g => Assert.True(plan.IsWalkable(g.At), $"graine {seed} : un gardien dans un mur"));
                Vector2 before = nook.Side.Before == 0 ? plan.Entrance : plan.Rooms[nook.Side.Before - 1].Center;
                Assert.True(Reaches(plan, before, nook.Spot, 1.8f), $"graine {seed} : on n'atteint pas {nook.Side.Kind}");
                if (nook.Side.Loop)
                {
                    // Les deux bouts rejoignent la route : on évite vraiment la salle d'à côté.
                    DenRoom beside = plan.Rooms[nook.Side.Before], after = plan.Rooms[nook.Side.Before + 1];
                    IReadOnlyList<Vector2> way = plan.Route(before, nook.Room.Center, 60);
                    IReadOnlyList<Vector2> on = plan.Route(nook.Room.Center, after.Center, 60);
                    Assert.NotEmpty(way);
                    Assert.NotEmpty(on);
                    Assert.All(way.Concat(on), p => Assert.True(Vector2.Distance(p, beside.Center) > beside.Radius - 0.5f, $"graine {seed} : la seconde route passe par la première"));
                }
                if (nook.Side.Kind == DenSideKind.Crawl)
                {
                    Assert.True(plan.IsWalkable(nook.FarSpot), $"graine {seed} : la fissure débouche dans un mur");
                    Assert.Same(plan.Rooms[^1], plan.RoomAt(nook.FarSpot));
                    Assert.NotEmpty(plan.Route(nook.FarSpot, plan.Hatch + (Vector2.Normalize(plan.Rooms[^1].Center - plan.Hatch) * 1.4f)));
                }
            }

            Assert.Contains(Enumerable.Range(0, 24), i => plan.IsWalkable(plan.Chest + (new Vector2(MathF.Cos(i * 0.26f), MathF.Sin(i * 0.26f)) * 1.3f)));
        }
    }
}
