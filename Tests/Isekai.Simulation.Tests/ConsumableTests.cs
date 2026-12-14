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

    [Fact]
    public void Shop_SellsOnlyWhatThePurseCanPay()
    {
        var bag = new Inventory();
        var purse = new Purse(20);
        Assert.Equal(0, Shop.Buy(bag, purse, "potion", 2, 12));
        Assert.Equal(12, Shop.Buy(bag, purse, "potion", 1, 12));
        Assert.Equal(8, purse.Gold);
        Assert.Equal(1, bag.Count("potion"));
    }

    [Fact]
    public void CampRest_IsSafeWithoutThreats_AndRiskyWithMany()
    {
        var random = new Common.SeededRandom(3);
        Assert.False(CampRest.Interrupted(0, random));
        int interrupted = 0;
        for (int i = 0; i < 1000; i++)
        {
            interrupted += CampRest.Interrupted(5, random) ? 1 : 0;
        }

        // Plafond de 60 % : environ 600 sur 1000.
        Assert.InRange(interrupted, 520, 680);
    }
}
