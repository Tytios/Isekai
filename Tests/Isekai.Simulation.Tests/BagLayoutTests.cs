using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Progression;
using Xunit;

namespace Isekai.Simulation.Tests;

public class BagLayoutTests
{
    private static Inventory Bag(params (string Id, int Count)[] items) => new(items.Select(i => new KeyValuePair<string, int>(i.Id, i.Count)));

    private static string Show(BagLayout layout, Inventory bag) => string.Join(" ", layout.Piles(bag).Select(p => $"{p.ItemId}{p.Count}"));

    [Fact]
    public void PilesFollowWhatTheBagReallyHolds()
    {
        Inventory bag = Bag(("herb", 5), ("log", 2));
        var layout = new BagLayout();
        Assert.Equal("herb5 log2", Show(layout, bag));

        layout.Split(0, 2);
        bag.Add("herb", 1);
        bag.Add("ore", 3);
        Assert.Equal("herb4 herb2 log2 ore3", Show(layout, bag));

        bag.TryRemove("herb", 3);
        bag.TryRemove("log", 2);
        Assert.Equal("herb3 ore3", Show(layout, bag));
    }

    [Fact]
    public void WhatIsSoldLeavesTheChosenPile()
    {
        Inventory bag = Bag(("herb", 10));
        var layout = new BagLayout();
        layout.Piles(bag);
        layout.Split(0, 4);
        layout.TakeFrom(0, 6);
        bag.TryRemove("herb", 6);
        Assert.Equal("herb4", Show(layout, bag));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(0, 5)]
    [InlineData(0, 9)]
    [InlineData(3, 1)]
    public void APileIsNeverSplitIntoNothing(int index, int count)
    {
        Inventory bag = Bag(("herb", 5));
        var layout = new BagLayout();
        layout.Piles(bag);
        Assert.False(layout.Split(index, count));
        Assert.Equal("herb5", Show(layout, bag));
    }

    [Fact]
    public void DroppingAPileMergesSwapsOrMovesIt()
    {
        Inventory bag = Bag(("herb", 5), ("log", 2), ("ore", 1));
        var layout = new BagLayout();
        layout.Piles(bag);
        layout.Split(0, 2);
        Assert.False(layout.Drop(1, 3));
        Assert.Equal("herb3 ore1 log2 herb2", Show(layout, bag));
        Assert.True(layout.Drop(0, 3));
        Assert.Equal("ore1 log2 herb5", Show(layout, bag));
        layout.Drop(0, 99);
        Assert.Equal("log2 herb5 ore1", Show(layout, bag));
        Assert.False(layout.Drop(1, 1));
        Assert.Equal("log2 herb5 ore1", Show(layout, bag));
    }

    [Fact]
    public void StackingAndSortingNeverLoseAnything()
    {
        Inventory bag = Bag(("herb", 9), ("log", 4), ("axe", 1));
        var layout = new BagLayout();
        layout.Piles(bag);
        layout.Split(1, 3);
        layout.Split(3, 1);
        layout.Sort(id => id == "axe" ? 0 : 1, id => id);
        Assert.Equal("axe1 herb6 herb3 log3 log1", Show(layout, bag));
        Assert.Equal(1, layout.Stack("log"));
        Assert.Equal(1, layout.Stack());
        Assert.Equal("axe1 herb9 log4", Show(layout, bag));
        Assert.Equal(bag.Items.Values.Sum(), layout.Capture(bag).Sum(p => p.Count));
    }

    [Fact]
    public void ADamagedLayoutRepairsItself()
    {
        Inventory bag = Bag(("herb", 3));
        var layout = new BagLayout(new[] { new BagPile("ghost", 4), new BagPile("herb", 8), new BagPile("herb", -2) });
        Assert.Equal("herb3", Show(layout, bag));
    }
}
