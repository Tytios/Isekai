using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Progression;
using Xunit;

namespace Isekai.Simulation.Tests;

public class StashTests
{
    [Fact]
    public void WhatGoesInComesOut()
    {
        var bag = new Inventory(new Dictionary<string, int> { ["herb"] = 9, ["log"] = 2 });
        var layout = new BagLayout();
        layout.Piles(bag);
        layout.Split(0, 4);
        var stash = new Stash();
        Assert.Equal(4, stash.Store(bag, layout, 1, 99));
        Assert.Equal((5, 4), (bag.Count("herb"), stash.Items.Count("herb")));
        // C'est bien la pile choisie qui est partie.
        Assert.Equal(new[] { new BagPile("herb", 5), new BagPile("log", 2) }, layout.Piles(bag));
        Assert.Equal(3, stash.Take(bag, layout, 0, 3));
        Assert.Equal((8, 1), (bag.Count("herb"), stash.Items.Count("herb")));
        Assert.Equal(0, stash.Take(bag, layout, 5, 1));
        Assert.Equal(0, stash.Store(bag, layout, 0, 0));
    }

    [Fact]
    public void TheWeaponInHandStaysInHand()
    {
        var known = new[] { "sword", "axe" }.Select(id => new WeaponDefinition(id, id, id, EquipSlot.MainHand, false, new[] { "card" }));
        var loadout = new Loadout(known, new[] { "sword", "axe" }, "sword");
        var stash = new Stash();
        Assert.False(stash.StoreWeapon(loadout, "sword"));
        Assert.True(stash.StoreWeapon(loadout, "axe"));
        Assert.False(stash.StoreWeapon(loadout, "axe"));
        Assert.DoesNotContain("axe", loadout.Owned);
        // Rachetée entre-temps : celle du coffre n'est pas perdue.
        loadout.Acquire("axe");
        Assert.False(stash.TakeWeapon(loadout, "axe"));
        Assert.Contains("axe", stash.Weapons);
        loadout.Remove("axe");
        Assert.True(stash.TakeWeapon(loadout, "axe"));
        Assert.True(stash.IsEmpty);
    }
}
