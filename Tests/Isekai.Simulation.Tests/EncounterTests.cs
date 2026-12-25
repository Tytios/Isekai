using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Hex;
using Isekai.Simulation.World;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>Rencontres de voyage : quand, où, et pas trop souvent.</summary>
public class EncounterTests
{
    private static readonly EncounterPlan[] Plans = { new("cart", 7, 20, true), new("stars", 21, 4, false), new("camp", 0, 24, false) };

    /// <summary>Une route court le long de l'axe R = 0.</summary>
    private static bool? Ground(HexCoord cell) => cell.R == 0 ? null : cell.R is 1 or -1;

    [Fact]
    public void Night_CrossesMidnight()
    {
        Assert.True(Plans[1].FitsHour(23));
        Assert.True(Plans[1].FitsHour(2));
        Assert.False(Plans[1].FitsHour(12));
    }

    [Fact]
    public void EachOne_KeepsItsHour_AndItsGround()
    {
        var seen = new HashSet<string>();
        var state = new EncounterState();
        for (int slot = 0; slot < 400; slot++)
        {
            double hour = (slot % 4 * 6) + 3;
            state = Encounters.Step(state, 7, slot / 4, hour, Plans, HexCoord.Zero, Ground);
            if (state.Id is not { } id)
            {
                continue;
            }

            seen.Add(id);
            EncounterPlan plan = Plans.Single(p => p.Id == id);
            var cell = new HexCoord(state.CellQ, state.CellR);
            Assert.True(plan.FitsHour(hour));
            Assert.Equal(plan.ByRoad, Ground(cell));
            Assert.InRange(cell.DistanceTo(HexCoord.Zero), Encounters.Nearest, Encounters.Farthest);
        }

        Assert.Equal(3, seen.Count);
    }

    [Fact]
    public void OneDrawPerSlot_AndTheSameAfterReloading()
    {
        for (int day = 0; day < 20; day++)
        {
            EncounterState first = Encounters.Step(new EncounterState(), 3, day, 9, Plans, HexCoord.Zero, Ground);
            Assert.Same(first, Encounters.Step(first, 3, day, 11, Plans, new HexCoord(9, 9), Ground));
            EncounterState again = Encounters.Step(new EncounterState(), 3, day, 10, Plans, HexCoord.Zero, Ground);
            Assert.Equal((first.Id, first.CellQ, first.CellR), (again.Id, again.CellQ, again.CellR));
        }
    }

    [Fact]
    public void Met_RestsForAWhile()
    {
        EncounterPlan[] only = { Plans[2] };
        var days = new List<int>();
        var state = new EncounterState();
        for (int day = 0; day < 60; day++)
        {
            state = Encounters.Step(state, 5, day, 9, only, HexCoord.Zero, Ground);
            if (state.Id is not null)
            {
                days.Add(day);
                state = Encounters.Close(state, day);
                Assert.Null(state.Id);
            }
        }

        Assert.True(days.Count > 2);
        Assert.All(days.Zip(days.Skip(1)), pair => Assert.True(pair.Second - pair.First >= Encounters.RestDays));
    }
}
