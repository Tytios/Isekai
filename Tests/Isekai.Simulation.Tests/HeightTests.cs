using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Progression;
using Isekai.Simulation.World;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>Hauteur en combat (§7.5) et évolution conditionnelle Estoc plongeant (§7.2).</summary>
public class HeightTests
{
    private static readonly CardDefinition Shot = new()
    {
        Id = "shot", Name = "Tir", Cost = 3, MinRange = 2, MaxRange = 4, Effects = new ICardEffect[] { new DamageEffect(3) },
    };

    private static HexMap FieldWithMound(HexCoord mound, int height)
    {
        HexMap field = TestCards.OpenField(6);
        field[mound] = new HexCell(HexTerrain.Grass, Height: height);
        return field;
    }

    [Fact]
    public void HigherGround_ExtendsRangedAttacks_AndUphillShortensThem()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero, Shot);
        Combatant monster = TestCards.Monster(new HexCoord(5, 0), hp: 30);
        CombatSession onMound = TestCards.Start(FieldWithMound(HexCoord.Zero, 1), hero, monster);
        Assert.True(onMound.CanTargetFrom(Shot, HexCoord.Zero, monster));

        Combatant hero2 = TestCards.Hero(HexCoord.Zero, Shot);
        Combatant monster2 = TestCards.Monster(new HexCoord(4, 0), hp: 30);
        CombatSession uphill = TestCards.Start(FieldWithMound(new HexCoord(4, 0), 1), hero2, monster2);
        Assert.False(uphill.CanTargetFrom(Shot, HexCoord.Zero, monster2));
    }

    [Fact]
    public void StrikingFromAbove_DealsBonusDamage_AndCountsAsAHighUse()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero, TestCards.Strike);
        Combatant monster = TestCards.Monster(new HexCoord(1, 0), hp: 30);
        CombatSession combat = TestCards.Start(FieldWithMound(HexCoord.Zero, 2), hero, monster);
        int flat = TestCards.Strike.Effects.OfType<DamageEffect>().Single().Amount;

        combat.TryPlayCard(hero, TestCards.InHand(hero, TestCards.Strike), monster);

        Assert.Equal(30 - flat - 2, monster.Hp);
        Assert.True(combat.CardUses.Single().FromAbove);
        CombatRewards rewards = CombatRewards.Compute(combat, hero, new ProgressionRules());
        Assert.Equal(1, rewards.Cards[TestCards.Strike.Id].HighUses);
    }

    [Fact]
    public void PlungingThrust_NeedsEnoughUsesFromAbove()
    {
        var rules = new ProgressionRules { CardLevelThresholds = new[] { 10 } };
        var progress = new HeroProgress(rules, 1, new[] { "thrust" }, new[] { "thrust" });
        progress.Apply(new CombatRewards(0, new Dictionary<string, CardReward> { ["thrust"] = new(10, 3, 2) }));

        Assert.False(progress.TryEvolve("thrust", "plunging", 2, requiredHighUses: 5));
        progress.Apply(new CombatRewards(0, new Dictionary<string, CardReward> { ["thrust"] = new(1, 3, 3) }));
        Assert.True(progress.TryEvolve("thrust", "plunging", 2, requiredHighUses: 5));
    }

    [Fact]
    public void Arena_RaisesMounds_ButKeepsStartsOnTheGround()
    {
        var starts = new[] { new HexCoord(-3, 0), new HexCoord(3, 0) };
        int raised = 0;
        for (int seed = 0; seed < 20; seed++)
        {
            HexMap arena = CombatArenaGenerator.Generate(new HexCell(HexTerrain.Grass), new HexCell?[6], 5, 7, seed, starts);
            raised += arena.Cells.Count(c => c.Value.Height > 0);
            Assert.All(starts, s => Assert.Equal(0, arena[s].Height));
        }

        Assert.True(raised > 20);
    }
}
