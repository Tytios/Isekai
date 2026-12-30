using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Progression;
using Isekai.Simulation.World;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>Les pistes à suivre, et les cartes d'une arme apprises une par une.</summary>
public class TrailTests
{
    [Fact]
    public void ATrail_LeadsAhead_AndIsTheSameForEveryone()
    {
        Trail trail = Trails.Lay(new TrailLog(), 7, HexCoord.Zero, HexDirection.East, _ => true, _ => true)!;
        Assert.InRange(trail.End.DistanceTo(HexCoord.Zero), Trails.Nearest, Trails.Farthest);
        HexCoord ahead = HexCoord.Direction(HexDirection.East) * Trails.Farthest;
        Assert.True(trail.End.DistanceTo(ahead) < Trails.Farthest);
        List<HexCoord> signs = trail.SignCells().ToList();
        Assert.Equal(1, signs[0].DistanceTo(HexCoord.Zero));
        Assert.Equal(1, signs[^1].DistanceTo(trail.End));
        Assert.Equal(trail.End, Trails.Lay(new TrailLog(), 7, HexCoord.Zero, HexDirection.East, _ => true, _ => true)!.End);
        Assert.Equal(signs, JsonSerializer.Deserialize<Trail>(JsonSerializer.Serialize(trail))!.SignCells());
    }

    [Fact]
    public void Trails_Vary_AndNeedRoom()
    {
        Assert.Null(Trails.Lay(new TrailLog(), 7, HexCoord.Zero, null, _ => false, _ => true));
        Assert.Null(Trails.Lay(new TrailLog(), 7, HexCoord.Zero, null, _ => true, _ => false));
        var log = new TrailLog();
        var seen = new HashSet<TrailKind>();
        for (int i = 0; i < 40; i++)
        {
            Trail trail = Trails.Lay(log, 3, HexCoord.Zero, null, _ => true, _ => true)!;
            Assert.NotEqual(log.Last, trail.Kind);
            seen.Add(trail.Kind);
            log = new TrailLog { Count = i + 1, Last = trail.Kind };
        }

        Assert.Equal(4, seen.Count);
    }

    private static readonly string[] Bow = { "shot", "quick", "aimed", "volley", "strike", "dodge" };

    [Fact]
    public void AWeapon_StartsWithABlowAndACover_ThenTeachesTheRest()
    {
        var known = WeaponLessons.Basics(Bow, c => c != "dodge").ToHashSet();
        Assert.Equal(new[] { "dodge", "shot" }, known.OrderBy(c => c));
        Assert.Null(WeaponLessons.Next(Bow, known.Contains, 3));
        Assert.Equal("quick", WeaponLessons.Next(Bow, known.Contains, 4));
        known.Add("quick");
        Assert.Null(WeaponLessons.Next(Bow, known.Contains, 9));
        Assert.Equal("aimed", WeaponLessons.Next(Bow, known.Contains, 10));
        known.UnionWith(Bow);
        Assert.Null(WeaponLessons.Next(Bow, known.Contains, 999));
        Assert.Equal(2, WeaponLessons.Basics(new[] { "a", "b", "c" }, _ => true).Count);
    }
}
