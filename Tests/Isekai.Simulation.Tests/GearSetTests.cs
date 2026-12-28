using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Progression;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>Les ensembles : un bonus par palier de pièces portées, et un niveau demandé.</summary>
public class GearSetTests
{
    private static readonly (string Id, GearKind Kind, WornSlot Slot)[] Pieces =
    {
        ("hat", GearKind.Hat, WornSlot.Hat), ("chest", GearKind.Chest, WornSlot.Chest), ("gloves", GearKind.Gloves, WornSlot.Gloves),
        ("pants", GearKind.Pants, WornSlot.Pants), ("boots", GearKind.Boots, WornSlot.Boots),
    };

    private static readonly GearSet Iron = new("iron", Pieces.Select(p => p.Id).ToList(), new GearSetBonus[]
    {
        new(3, new GearStats(Armor: 1)), new(5, new GearStats(MaxHp: 2), GearKnack.Thorns, 3),
    });

    private static Outfit Wearing(int count)
        => new(Pieces.ToDictionary(p => p.Id, p => new GearDefinition(p.Id, p.Kind, new GearStats(MaxHp: 1), Level: 7)), Pieces.Take(count).ToDictionary(p => p.Slot, p => p.Id)) { Sets = new[] { Iron } };

    [Theory]
    [InlineData(2, 2, 0, 0)]
    [InlineData(3, 3, 1, 0)]
    [InlineData(4, 4, 1, 0)]
    [InlineData(5, 7, 1, 3)]
    public void Bonuses_AddUp_AtEachStep(int worn, int hp, int armor, int thorns)
    {
        Outfit outfit = Wearing(worn);
        Assert.Equal((hp, armor, thorns), (outfit.Stats.MaxHp, outfit.Stats.Armor, outfit.PerksWith(Perks.None).Thorns));
    }

    [Fact]
    public void WornOutPiece_NoLongerCounts()
    {
        Outfit outfit = Wearing(5);
        outfit.Works = piece => piece.ItemId != "hat";
        Assert.Equal(4, outfit.CountOf(Iron));
        Assert.Equal(0, outfit.PerksWith(Perks.None).Thorns);
    }

    [Fact]
    public void Piece_StaysInTheBag_UntilTheHeroIsStrongEnough()
    {
        Outfit outfit = Wearing(0);
        int level = 6;
        outfit.HeroLevel = () => level;
        var bag = new Inventory(new Dictionary<string, int> { ["hat"] = 1 });
        Assert.False(outfit.Equip("hat", bag));
        Assert.Equal(1, bag.Count("hat"));
        level = 7;
        Assert.True(outfit.Equip("hat", bag));
    }

    [Fact]
    public void OldSave_KeepsWhatItWore()
    {
        Outfit outfit = Wearing(3);
        outfit.HeroLevel = () => 1;
        Assert.Equal(3, outfit.Worn.Count);
    }
}
