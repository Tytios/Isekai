using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Hex;
using Isekai.Simulation.World;
using Xunit;

namespace Isekai.Simulation.Tests;

public class GreatBeastsTests
{
    private static readonly HexCoord Village = new(14, 6);

    [Fact]
    public void Trail_LeadsAwayFromTheVillage_AndNeverChanges()
    {
        for (int seed = 0; seed < 40; seed++)
        {
            IReadOnlyList<HexCoord> trail = GreatBeasts.Trail(Village, "old_root", 0, _ => true, seed);
            Assert.Equal(GreatBeasts.Traces + 1, trail.Count);
            Assert.Equal(trail.Count, trail.Distinct().Count());
            Assert.Equal(trail, GreatBeasts.Trail(Village, "old_root", 0, _ => true, seed));
            Assert.InRange(trail[^1].DistanceTo(Village), GreatBeasts.NearestDen, GreatBeasts.FarthestDen);
            // Chaque étape rapproche d'elle.
            Assert.All(trail.Zip(trail.Skip(1)), p => Assert.True(p.First.DistanceTo(trail[^1]) > p.Second.DistanceTo(trail[^1])));
            Assert.All(trail, c => Assert.True(c.DistanceTo(Village) >= GreatBeasts.FirstTrace));
        }
    }

    [Fact]
    public void Trail_KeepsToFreeGround_OrIsEmpty()
    {
        IReadOnlyList<HexCoord> trail = GreatBeasts.Trail(Village, "old_root", 0, c => c.Q % 3 != 0, 7);
        Assert.Equal(GreatBeasts.Traces + 1, trail.Count);
        Assert.All(trail, c => Assert.NotEqual(0, c.Q % 3));
        Assert.Empty(GreatBeasts.Trail(Village, "old_root", 0, _ => false, 7));
    }

    [Fact]
    public void AfterItFalls_AnotherComesLater_ElsewhereAndFromTheFirstTrace()
    {
        GreatBeastState state = GreatBeasts.Read(GreatBeasts.Read(GreatBeasts.Read(new GreatBeastState())));
        Assert.Equal(GreatBeasts.Traces, state.Step);
        state = GreatBeasts.Fall(state, day: 5);
        Assert.Equal(new GreatBeastState(0, 1, 5 + GreatBeasts.RestDays), state);
        Assert.False(GreatBeasts.IsAbout(state, 6));
        Assert.True(GreatBeasts.IsAbout(state, 5 + GreatBeasts.RestDays));
        Assert.True(Enumerable.Range(0, 5).Select(n => GreatBeasts.Trail(Village, "old_root", n, _ => true, 3)[^1]).Distinct().Count() > 1);
    }

    /// <summary>La bête qui te bat : toujours près du village, jamais deux fois au même endroit parce qu'on l'a croisée.</summary>
    [Fact]
    public void Haunt_StaysAroundTheVillage_AndMoves()
    {
        HexCoord village = new(4, -2);
        var spots = Enumerable.Range(0, 20).Select(day => GreatBeasts.Haunt(village, day, 0, _ => true, 7)!.Value).ToList();
        Assert.All(spots, s => Assert.InRange(s.DistanceTo(village), GreatBeasts.NearestHaunt, GreatBeasts.FarthestHaunt));
        Assert.True(spots.Distinct().Count() > 10);
        Assert.Equal(spots[3], GreatBeasts.Haunt(village, 3, 0, _ => true, 7));
        Assert.NotEqual(spots[3], GreatBeasts.Haunt(village, 3, 1, _ => true, 7));
        Assert.Null(GreatBeasts.Haunt(village, 0, 0, _ => false, 7));
    }

    [Fact]
    public void Meet_KeepsTheBestBout()
    {
        GreatBeastState state = GreatBeasts.Meet(GreatBeasts.Meet(new GreatBeastState(), 30), 12);
        Assert.Equal((2, 30), (state.Step, state.Best));
    }
}
