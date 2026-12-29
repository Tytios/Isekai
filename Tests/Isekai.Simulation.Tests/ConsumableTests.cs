using System.Collections.Generic;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Town;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>Consommables du sac et achats chez le marchand.</summary>
public class ConsumableTests
{
    private static readonly ItemUse Ration = new(RestoreStamina: 25);
    private static readonly ItemUse Potion = new(HealHp: 15);
    private static readonly ItemUse CampKit = new(EstablishesCamp: true);

    [Fact]
    public void Ration_RestoresStamina_AndIsConsumed()
    {
        var bag = new Inventory(new Dictionary<string, int> { ["ration"] = 2 });
        var stamina = new Stamina(new FatigueRules(), current: 50);

        ItemUseResult? result = Consumables.Use("ration", Ration, bag, 10, 30, stamina, canCamp: false);

        Assert.Equal(25, result?.StaminaRecovered);
        Assert.Equal(75, stamina.Current);
        Assert.Equal(1, bag.Count("ration"));
    }

    [Fact]
    public void Potion_HealsUpToTheMaximum_AndIsRefusedWhenUseless()
    {
        var bag = new Inventory(new Dictionary<string, int> { ["potion"] = 1 });
        var stamina = new Stamina(new FatigueRules());

        Assert.Null(Consumables.Use("potion", Potion, bag, 30, 30, stamina, canCamp: false));
        Assert.Equal(1, bag.Count("potion"));

        ItemUseResult? result = Consumables.Use("potion", Potion, bag, 20, 30, stamina, canCamp: false);
        Assert.Equal(30, result?.HpAfter);
        Assert.Equal(10, result?.Healed);
        Assert.Equal(0, bag.Count("potion"));
    }

    [Fact]
    public void CampKit_NeedsAPlaceToCamp()
    {
        var bag = new Inventory(new Dictionary<string, int> { ["kit"] = 1 });
        var stamina = new Stamina(new FatigueRules());

        Assert.Null(Consumables.Use("kit", CampKit, bag, 30, 30, stamina, canCamp: false));
        Assert.True(Consumables.Use("kit", CampKit, bag, 30, 30, stamina, canCamp: true)?.CampRequested);
        Assert.Null(Consumables.Use("kit", CampKit, bag, 30, 30, stamina, canCamp: true));
    }

    [Theory]
    [InlineData(0, 4, 0)]
    [InlineData(0, 11, 10)]
    [InlineData(0, 200, 30)]
    [InlineData(1, 4, 20)]
    [InlineData(2, 11, 50)]
    [InlineData(5, 200, 60)]
    public void A_night_is_quiet_near_a_village_and_risky_far_away(int threats, int cells, int chance) => Assert.Equal(chance, CampRest.WakeChance(threats, cells));

    [Fact]
    public void Eating_first_heals_more_and_waking_up_halves_the_night()
    {
        Assert.Equal(40, CampRest.HpAfter(10, 40, fed: true, woken: false));
        Assert.Equal(28, CampRest.HpAfter(10, 40, fed: false, woken: false));
        Assert.Equal(25, CampRest.HpAfter(10, 40, fed: true, woken: true));
        Assert.Equal(40, CampRest.HpAfter(40, 40, fed: false, woken: true));
    }

    [Fact]
    public void Care_by_the_fire_never_makes_it_new()
    {
        var gear = new Upkeep(new Dictionary<string, int> { ["sword"] = 90 });

        Assert.True(gear.Mend("sword", 100, CampRest.CareShare, CampRest.CareCeiling));
        Assert.Equal(35, gear.Left("sword", 100));
        Assert.True(gear.Mend("sword", 100, CampRest.CareShare, CampRest.CareCeiling));
        Assert.True(gear.Mend("sword", 100, CampRest.CareShare, CampRest.CareCeiling));
        Assert.Equal(75, gear.Left("sword", 100));
        Assert.False(gear.Mend("sword", 100, CampRest.CareShare, CampRest.CareCeiling));
    }
}
