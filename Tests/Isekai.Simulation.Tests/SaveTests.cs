using System.Collections.Generic;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Saves;
using Xunit;

namespace Isekai.Simulation.Tests;

public class SaveTests
{
    private static readonly ProgressionRules Rules = new();

    private static HeroProgress NewHero()
        => new(Rules, 1, new[] { "strike", "parry", "prepared", "thrust" }, new[] { "strike", "parry", "prepared" });

    [Fact]
    public void RoundTrip_KeepsHeroAndWorld()
    {
        HeroProgress hero = NewHero();
        hero.Apply(new CombatRewards(130, new Dictionary<string, CardReward> { ["strike"] = new(45, 3) }));
        hero.TryAddToCollection("rare_bite");
        Assert.True(hero.TrySetDeck(new[] { "strike", "prepared", "thrust", "rare_bite" }));

        var save = new SaveGame
        {
            Hero = SaveCodec.Capture(hero, 21, 64, new HexCoord(2, -3)),
            World = new WorldSave { DefeatedSpawns = { SaveCodec.SpawnKey("wolf", new HexCoord(6, -6)) } },
        };

        SaveGame? loaded = SaveCodec.FromJson(SaveCodec.ToJson(save));
        Assert.NotNull(loaded);
        HeroProgress restored = SaveCodec.Restore(Rules, loaded!.Hero);

        Assert.Equal(hero.Level, restored.Level);
        Assert.Equal(hero.Xp, restored.Xp);
        Assert.Equal(hero.Collection, restored.Collection);
        Assert.Equal(hero.Deck, restored.Deck);
        Assert.Equal(hero.Card("strike").Level, restored.Card("strike").Level);
        Assert.Equal(3, restored.Card("strike").Uses);
        Assert.Equal(21, loaded.Hero.Hp);
        Assert.Equal(64, loaded.Hero.Stamina);
        Assert.Equal(new HexCoord(2, -3), loaded.Hero.Cell);
        Assert.Contains("wolf@6,-6", loaded.World.DefeatedSpawns);
    }

    [Fact]
    public void BrokenOrFutureSave_IsRejected()
    {
        Assert.Null(SaveCodec.FromJson("{ pas du json"));
        Assert.Null(SaveCodec.FromJson(SaveCodec.ToJson(new SaveGame { Version = SaveGame.CurrentVersion + 1 })));
    }

    [Fact]
    public void Restore_DropsUnknownDeckCards()
    {
        var save = new HeroSave { Collection = { "strike", "parry" }, Deck = { "strike", "vanished_card", "parry" } };

        HeroProgress restored = SaveCodec.Restore(Rules, save);

        Assert.Equal(new[] { "strike", "parry" }, restored.Deck);
    }
}
