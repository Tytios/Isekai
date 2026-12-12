using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Saves;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>Butin des monstres et sac du héros.</summary>
public class LootTests
{
    /// <summary>Hasard truqué : renvoie toujours la même valeur (bornée à l'intervalle demandé).</summary>
    private sealed class FixedRandom : IRandom
    {
        private readonly int _value;

        public FixedRandom(int value) => _value = value;

        public int Next(int minInclusive, int maxExclusive) => System.Math.Clamp(_value, minInclusive, maxExclusive - 1);
    }

    private static readonly LootDrop[] Table =
    {
        new("monster", "pelt", 0.6f, 1, 2),
        new("monster", "fang", 1f),
        new("other", "jelly", 1f),
    };

    private static (CombatSession Combat, Combatant Hero) Fight(bool win)
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        Combatant monster = TestCards.Monster(new HexCoord(1, 0), hp: 4);
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, monster);
        if (win)
        {
            Assert.True(combat.TryPlayCard(hero, TestCards.InHand(hero, TestCards.Strike), monster));
        }
        else
        {
            combat.DealDamage(monster, hero, 999);
        }

        return (combat, hero);
    }

    [Fact]
    public void KilledMonster_DropsItsOwnLoot_ByChance()
    {
        (CombatSession combat, Combatant hero) = Fight(win: true);

        // 5 999 < 6 000 : la peau tombe, et la quantité tirée est la plus haute (2).
        var lucky = new Inventory();
        var gained = Loot.Roll(combat, hero, Table, lucky, new FixedRandom(5_999));
        Assert.Equal(2, gained["pelt"]);
        Assert.Equal(1, gained["fang"]);
        Assert.False(gained.ContainsKey("jelly"));
        Assert.Equal(2, lucky.Count("pelt"));

        // 6 000 : la peau ne tombe pas, le croc (100 %) si.
        var unlucky = new Inventory();
        Loot.Roll(combat, hero, Table, unlucky, new FixedRandom(6_000));
        Assert.Equal(0, unlucky.Count("pelt"));
        Assert.Equal(1, unlucky.Count("fang"));
    }

    [Fact]
    public void Defeat_GivesNoLoot()
    {
        (CombatSession combat, Combatant hero) = Fight(win: false);
        Assert.Equal(CombatOutcome.Defeat, combat.Outcome);

        var inventory = new Inventory();
        Assert.Empty(Loot.Roll(combat, hero, Table, inventory, new FixedRandom(0)));
        Assert.Empty(inventory.Items);
    }

    [Fact]
    public void Inventory_StacksAndRemoves_AndSurvivesASave()
    {
        var inventory = new Inventory();
        inventory.Add("fang", 2);
        inventory.Add("fang", 1);
        inventory.Add("pelt", 0);
        Assert.Equal(3, inventory.Count("fang"));
        Assert.False(inventory.Items.ContainsKey("pelt"));

        Assert.False(inventory.TryRemove("fang", 4));
        Assert.True(inventory.TryRemove("fang", 3));
        Assert.Empty(inventory.Items);

        inventory.Add("jelly", 5);
        var progress = new HeroProgress(new ProgressionRules(), 1, new[] { "strike" }, new[] { "strike" });
        string json = SaveCodec.ToJson(new SaveGame { Hero = SaveCodec.Capture(progress, 10, 50, HexCoord.Zero, inventory) });
        SaveGame? loaded = SaveCodec.FromJson(json);

        Assert.NotNull(loaded);
        Assert.Equal(5, new Inventory(loaded.Hero.Items).Count("jelly"));
    }
}
