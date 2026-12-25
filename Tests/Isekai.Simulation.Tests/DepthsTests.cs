using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Living;
using Isekai.Simulation.World;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>Les donjons se remplissent, débordent un peu, et le monde y remet de l'ordre.</summary>
public class DepthsTests
{
    private const double Quarter = 100;

    private static readonly Delve Mill = new("mill", "Le moulin", "goblin", "Gobelin", "Gobelins", new HexCoord(4, 0), 3, 4, 2);

    private static (Depths Depths, Wilds Wilds) World(int seed = 1, DungeonState? saved = null)
    {
        var wilds = new Wilds(seed, new WildRules(), new Veterans());
        var depths = new Depths(seed, wilds);
        depths.Open(Mill, saved);
        return (depths, wilds);
    }

    private static List<DepthEvent> Live(Depths depths, int days, int from = 0)
        => Enumerable.Range(from * 4, days * 4).SelectMany(s => depths.Step(s, Quarter)).ToList();

    [Fact]
    public void LaisseASoiMeme_IlSeRemplitPuisDeborde_SansNoyerLeMonde()
    {
        for (int seed = 0; seed < 30; seed++)
        {
            (Depths depths, Wilds wilds) = World(seed);
            Assert.False(depths.IsWorrying(Mill));
            Assert.Empty(Live(depths, 5));

            List<DepthEvent> events = Live(depths, 12, 5);
            Assert.Contains(events, e => e.Out > 0);
            Live(depths, 100, 17);
            Assert.Equal(Depths.MaxOutside, depths.Outside(Mill));
            Assert.Equal(Depths.Limit(Mill), depths.StateOf("mill").Population);
            Assert.True(depths.IsWorrying(Mill));
            // Ceux qui sont dehors ne font pas de petits, et sont tous de trop.
            Herd outside = wilds.Of(Mill.StrayId)!;
            Assert.Equal(outside.Population, wilds.Excess(outside));
        }
    }

    [Fact]
    public void ToutLeMondeEstQuelquePart_EtLeMaitreAuFond()
    {
        (Depths depths, _) = World();
        for (int day = 0; day < 40; day++)
        {
            Live(depths, 1, day);
            IReadOnlyList<int> crowds = depths.Crowds(Mill);
            Assert.Equal(depths.StateOf("mill").Population, crowds.Sum());
            Assert.All(crowds, c => Assert.InRange(c, 1, DenPlan.MaxPosts));
        }
    }

    [Fact]
    public void UneSalleVideeLeReste_PuisIlsLaReprennent()
    {
        (Depths depths, _) = World();
        int before = depths.StateOf("mill").Population;
        depths.Fell(Mill, depths.Crowds(Mill)[0]);
        depths.Clear(Mill, 0, 10);
        Assert.True(depths.StateOf("mill").Population < before);
        Assert.Equal(0, depths.Crowds(Mill)[0]);
        Live(depths, 2);
        Assert.Equal(0, depths.Crowds(Mill)[0]);
        Live(depths, 6, 2);
        Assert.True(depths.Crowds(Mill)[0] > 0);
    }

    [Fact]
    public void ViderLeFond_LaisseLaPaix_PuisDautresArrivent()
    {
        (Depths depths, _) = World();
        for (int room = 0; room < Mill.Rooms; room++)
        {
            depths.Fell(Mill, depths.Crowds(Mill)[room]);
            depths.Clear(Mill, room, 0);
        }

        Assert.Equal(0, depths.StateOf("mill").Population);
        Assert.All(depths.Crowds(Mill), c => Assert.Equal(0, c));
        Assert.Empty(Live(depths, (int)Dungeons.ReturnDays));
        Assert.Contains(Live(depths, 1, (int)Dungeons.ReturnDays), e => e.Out == 0);
        Assert.Equal(1, depths.StateOf("mill").Times);
        Assert.All(depths.Crowds(Mill), c => Assert.True(c > 0));
    }

    [Fact]
    public void LesAventuriersFontDeLaPlace_MaisLaissentLeMaitreEtLeCoffre()
    {
        (Depths depths, Wilds wilds) = World();
        Live(depths, 60);
        Assert.True(depths.Thin(Mill, 60) > Depths.MaxOutside);
        Assert.Equal(0, wilds.Of(Mill.StrayId)!.Population);
        Assert.False(depths.IsWorrying(Mill));
        Assert.True(depths.StateOf("mill").Population >= 1);
        Assert.True(depths.Crowds(Mill)[^1] >= 1);
        Assert.False(depths.StateOf("mill").Looted);
        Assert.Null(depths.StateOf("mill").EmptyAt);
    }

    [Fact]
    public void TenuParLeHeros_RienNYBouge_EtLaSauvegardeRendLeMeme()
    {
        (Depths depths, _) = World();
        Live(depths, 3);
        DungeonState before = depths.StateOf("mill");
        depths.IsHeld = id => id == "mill";
        Live(depths, 20, 3);
        Assert.Equal(before, depths.StateOf("mill"));

        (Depths again, _) = World(1, depths.Capture().Single());
        Assert.Equal(before, again.StateOf("mill"));
    }
}
