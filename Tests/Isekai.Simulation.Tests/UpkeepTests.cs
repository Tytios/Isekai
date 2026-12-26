using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Progression;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>L'usure et les réparations ; l'arme du dos et le deck de chaque équipement.</summary>
public class UpkeepTests
{
    private static readonly WeaponDefinition Sword = new("sword", "Épée", "sword", EquipSlot.MainHand, false, new[] { "s1", "s2", "s3", "s4" });
    private static readonly WeaponDefinition Bow = new("bow", "Arc", "bow", EquipSlot.MainHand, true, new[] { "b1", "b2", "b3" });
    private static readonly WeaponDefinition Shield = new("shield", "Bouclier", "shield", EquipSlot.OffHand, false, new[] { "h1", "h2" });
    private static readonly WeaponDefinition Dagger = new("dagger", "Dague", "dagger", EquipSlot.MainHand, false, new[] { "d1" });

    private static Loadout Hands(string? off = null) => new(new[] { Sword, Bow, Shield, Dagger }, new[] { "sword", "bow", "shield", "dagger" }, "sword", off);

    private static string Family(string card) => card[0] switch { 's' => "sword", 'b' => "bow", 'h' => "shield", 'd' => "dagger", 'm' => "magic", _ => string.Empty };

    private static bool Attack(string card) => card[1] is '1' or '2';

    [Fact]
    public void AWeapon_WearsOut_ButNeverBreaks()
    {
        var upkeep = new Upkeep();
        Assert.False(upkeep.Use("sword", 40, 30));
        Assert.Equal((Condition.Good, 0), (upkeep.ConditionOf("sword", 40), upkeep.PowerPenalty("sword", 40)));
        Assert.True(upkeep.Use("sword", 40, 1));
        Assert.Equal((Condition.Worn, Upkeep.WornPenalty), (upkeep.ConditionOf("sword", 40), upkeep.PowerPenalty("sword", 40)));
        Assert.True(upkeep.Use("sword", 40, 500));
        Assert.Equal((Condition.Spent, 0), (upkeep.ConditionOf("sword", 40), upkeep.Left("sword", 40)));

        Assert.False(upkeep.Use("fists", 0, 10));
        Assert.Equal(Condition.Good, upkeep.ConditionOf("fists", 0));
    }

    [Fact]
    public void RepairPrice_FollowsTheDamage_AndWhatTheCraftsmanCanDo()
    {
        var upkeep = new Upkeep(new Dictionary<string, int> { ["sword"] = 60 });
        Assert.Equal(30, upkeep.RepairPrice("sword", 100, 50));
        Assert.Equal(5, upkeep.RepairPrice("sword", 100, 50, 0.5f));
        Assert.Equal(0, upkeep.RepairPrice("sword", 100, 50, 0.4f));
        Assert.Equal(0, upkeep.RepairPrice("bow", 100, 50));

        Assert.True(upkeep.Mend("sword", 100, 0.35f));
        Assert.Equal(75, upkeep.Left("sword", 100));
        Assert.True(upkeep.Mend("sword", 100));
        Assert.Empty(upkeep.Wear);
        Assert.False(upkeep.Mend("sword", 100));
    }

    [Fact]
    public void ASpentGarment_ProtectsHalfAsMuch()
    {
        var vest = new GearDefinition("vest", GearKind.Chest, new GearStats { MaxHp = 6, Armor = 2 });
        var upkeep = new Upkeep(new Dictionary<string, int> { ["vest"] = 50 });
        Assert.Equal((3, 1), (upkeep.Effective(vest, 50).MaxHp, upkeep.Effective(vest, 50).Armor));
        Assert.Equal(6, upkeep.Effective(vest, 100).MaxHp);
    }

    [Fact]
    public void TheBack_HoldsASecondWeapon_AndSwapsBothHands()
    {
        Loadout loadout = Hands("shield");
        Assert.False(loadout.Swap());
        Assert.True(loadout.PutOnBack("bow"));
        Assert.False(loadout.PutOnBack("sword"));
        Assert.True(loadout.Swap());
        Assert.Equal(("bow", "sword", "shield"), (loadout.MainHand!.Id, loadout.BackMain!.Id, loadout.BackOff!.Id));
        Assert.Equal("sword+shield", loadout.Back!.DeckKey);
        Assert.True(loadout.Swap());
        Assert.Equal("shield", loadout.OffHand!.Id);
    }

    [Fact]
    public void TakingANewWeapon_SendsTheOldOneToTheBack()
    {
        Loadout loadout = Hands("shield");
        Assert.True(loadout.Equip("dagger"));
        Assert.Equal(("dagger", "shield", "sword"), (loadout.MainHand!.Id, loadout.OffHand!.Id, loadout.BackMain!.Id));
        Assert.True(loadout.Equip("bow"));
        Assert.Equal(("bow", "dagger", "shield"), (loadout.MainHand!.Id, loadout.BackMain!.Id, loadout.BackOff!.Id));
        Assert.Null(loadout.OffHand);

        // Une arme donnée ou rangée au coffre quitte aussi le dos.
        loadout.Remove("dagger");
        Assert.Null(loadout.Back);
    }

    [Fact]
    public void EveryDeck_IsPlayable_WithTheWeaponItIsFor()
    {
        string[] all = { "s1", "s2", "s3", "s4", "b1", "b2", "b3", "h1", "h3", "m1", "x3" };
        IReadOnlyList<string> bow = new Loadout(new[] { Sword, Bow, Shield }, new[] { "bow" }, "bow").DeckFor(new[] { "s1", "x3", "m1" }, all, 5, Family, Attack);
        Assert.DoesNotContain("s1", bow);
        Assert.Equal(new[] { "x3", "m1" }, bow.Take(2));
        Assert.Contains("b1", bow);

        IReadOnlyList<string> guard = Hands("shield").DeckFor(System.Array.Empty<string>(), all, 4, Family, Attack);
        Assert.Contains(guard, c => Family(c) == "shield");
        Assert.InRange(guard.Count(c => Family(c) == "sword"), 1, Loadout.MainHandCardsWithOffHand);
        Assert.Equal(4, guard.Count);
    }

    [Fact]
    public void AnImprovedWeapon_TakesThePlaceOfTheOldOne()
    {
        Loadout hands = Hands();
        Assert.True(hands.PutOnBack("bow"));
        hands.Remove("dagger");

        Assert.True(hands.Transform("bow", "dagger"));
        Assert.Equal("dagger", hands.BackMain?.Id);
        Assert.Equal("sword", hands.MainHand?.Id);
        Assert.DoesNotContain("bow", hands.Owned);
        Assert.False(hands.Transform("bow", "dagger"));
        Assert.False(hands.Transform("dagger", "sword"));
    }

    [Fact]
    public void Handling_IsCounted_Saved_AndForgottenWithTheWeapon()
    {
        var upkeep = new Upkeep(handled: new Dictionary<string, int> { ["bow"] = 4 });
        upkeep.Handle("bow");
        Assert.Equal(5, upkeep.Handled["bow"]);
        upkeep.Forget("bow");
        Assert.Empty(upkeep.Handled);
    }
}
