using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Common;
using Isekai.Simulation.Heroes;
using Isekai.Simulation.Network;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Saves;
using Xunit;

namespace Isekai.Simulation.Tests;

public class HeroLookTests
{
    private static readonly HeroLookOptions Options = new(2, 3, new[] { "rose", "ebony" }, new[] { "blue", "brown" },
        new[] { "short", "long", string.Empty }, new[] { "brown", "red" }, new[] { string.Empty, "full" }, new[] { string.Empty, "cheek" });

    [Fact]
    public void DefaultTakesTheFirstOfEachList()
    {
        HeroLook look = Options.Default;
        Assert.Equal((1, 1, "rose", "blue", "short", "brown", string.Empty, string.Empty), (look.Body, look.Face, look.Skin, look.Eyes, look.Hair, look.HairColor, look.Beard, look.Scar));
        Assert.Equal((0.5f, 0f, 0f), (look.Height, look.Build, look.Muscle));
    }

    [Fact]
    public void CleanKeepsValidChoices()
    {
        var look = new HeroLook { Name = "Lina", Body = 2, Face = 3, Height = 1f, Build = -1f, Muscle = 0.4f, Skin = "ebony", Eyes = "brown", Hair = string.Empty, HairColor = "red", Beard = "full", Scar = "cheek", Worn = "Hat=cap" };
        Assert.Equal(look, Options.Clean(look));
    }

    [Fact]
    public void CleanRepairsUnknownOrBrokenValues()
    {
        HeroLook look = Options.Clean(new HeroLook { Body = 9, Face = -4, Height = float.NaN, Build = 5f, Muscle = -2f, Skin = "gone", Hair = "gone", Beard = null!, Scar = "gone", Worn = null! });
        Assert.Equal((2, 1, 0.5f, 1f, 0f), (look.Body, look.Face, look.Height, look.Build, look.Muscle));
        Assert.Equal(("rose", "short", string.Empty, string.Empty), (look.Skin, look.Hair, look.Beard, look.Scar));
    }

    [Theory]
    [InlineData("  Lina   de\tl'Est ", "Lina de l'Est")]
    [InlineData("Un nom vraiment beaucoup trop long", "Un nom vraiment be")]
    [InlineData(null, "")]
    public void NamesAreTidied(string? typed, string expected) => Assert.Equal(expected, HeroLookOptions.CleanName(typed));

    [Fact]
    public void RandomLooksAreValidVariedAndKeepTheName()
    {
        List<HeroLook> looks = Enumerable.Range(0, 200).Select(i => Options.Random(new SeededRandom(i + 1), "Lina")).ToList();
        Assert.All(looks, look => Assert.Equal(look, Options.Clean(look)));
        Assert.All(looks, look => Assert.Equal("Lina", look.Name));
        Assert.Equal(2, looks.Select(l => l.Body).Distinct().Count());
        Assert.Equal(3, looks.Select(l => l.Hair).Distinct().Count());
        Assert.InRange(looks.Count(l => l.Beard.Length > 0), 1, 80);
    }

    [Fact]
    public void OnlyTheFirstBodyGetsARandomBeard()
        => Assert.All(Enumerable.Range(0, 200).Select(i => Options.Random(new SeededRandom(i))).Where(l => l.Body == 2), look => Assert.Empty(look.Beard));

    [Fact]
    public void LookReachesTheOtherPlayer()
    {
        HeroLook look = Options.Default with { Name = "Lina", Body = 2 };
        var welcome = Assert.IsType<WelcomeMessage>(NetCodec.Decode(NetCodec.Encode(new WelcomeMessage(1, 2, 0, 0, true, Look: look))));
        Assert.Equal(look, welcome.Look);
    }

    [Fact]
    public void WornPieces_AreReadBack_WhateverTheOrder()
    {
        var worn = new Dictionary<WornSlot, string> { [WornSlot.Boots] = "boots", [WornSlot.Hat] = "cap", [WornSlot.LeftEar] = "ring" };
        HeroLook look = new HeroLook().Wearing(worn);
        Assert.Equal(look, new HeroLook().Wearing(worn.Reverse()));
        Assert.Equal(worn.OrderBy(w => w.Key), look.Clothes().OrderBy(w => w.Key));
        Assert.Empty(new HeroLook().Clothes());
        Assert.Equal("cap", Assert.Single(new HeroLook { Worn = "Hat=cap;Tail=ribbon;99=x;Belt=;;oops" }.Clothes()).Value);
        var sent = Assert.IsType<OutfitMessage>(NetCodec.Decode(NetCodec.Encode(new OutfitMessage(look))));
        Assert.Equal(look, sent.Look);
    }

    [Fact]
    public void Outfit_TellsWhenItChanges()
    {
        var bag = new Inventory();
        bag.Add("cap", 1);
        var outfit = new Outfit(new Dictionary<string, GearDefinition> { ["cap"] = new("cap", GearKind.Hat, new GearStats()) });
        int changes = 0;
        outfit.Changed += () => changes++;
        Assert.True(outfit.Equip("cap", bag));
        Assert.False(outfit.Equip("cap", bag));
        Assert.True(outfit.Unequip(WornSlot.Hat, bag));
        Assert.False(outfit.Unequip(WornSlot.Hat, bag));
        Assert.Equal(2, changes);
    }

    [Fact]
    public void LookSurvivesTheSaveAndOldSavesHaveNone()
    {
        HeroLook look = Options.Default with { Name = "Lina", Build = 0.25f };
        SaveGame? read = SaveCodec.FromJson(SaveCodec.ToJson(new SaveGame { Hero = new HeroSave { Look = look } }));
        Assert.Equal(look, read!.Hero.Look);
        Assert.Null(SaveCodec.FromJson("{\"Version\":2,\"Hero\":{\"Level\":3}}")!.Hero.Look);
    }
}
