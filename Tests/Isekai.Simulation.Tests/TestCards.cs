using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;

namespace Isekai.Simulation.Tests;

/// <summary>Cartes et combats types pour les tests (valeurs proches des données du jeu).</summary>
internal static class TestCards
{
    public static readonly CardDefinition Strike = new()
    {
        Id = "strike", Name = "Coup droit", Cost = 4, Effects = new ICardEffect[] { new DamageEffect(4) },
    };

    public static readonly CardDefinition Parry = new()
    {
        Id = "parry", Name = "Parade", Kind = CardKind.Skill, Targeting = CardTargeting.Self, Cost = 3,
        Effects = new ICardEffect[] { new BlockEffect(5) },
    };

    public static readonly CardDefinition PreparedBlow = new()
    {
        Id = "prepared", Name = "Coup préparé", Cost = 6, EndsTurn = true,
        Effects = new ICardEffect[] { new PrepareStrikeEffect(10) },
    };

    public static readonly CardDefinition SpitStatus = new()
    {
        Id = "spit_status", Name = "Crachat", Kind = CardKind.Status, Targeting = CardTargeting.Self,
        Cost = 2, ExhaustOnPlay = true, InHandMoveCostMultiplier = 2,
    };

    public static readonly CardDefinition FearStatus = new()
    {
        Id = "fear", Name = "Peur", Kind = CardKind.Status, Targeting = CardTargeting.Self,
        Cost = 1, ExhaustOnPlay = true, InHandAttackCostBonus = 1,
    };

    public static readonly CardDefinition VenomStatus = new()
    {
        Id = "venom", Name = "Venin", Kind = CardKind.Status, Targeting = CardTargeting.Self,
        Cost = 2, ExhaustOnPlay = true, InHandDamagePerTurn = 2,
    };

    public static readonly CardDefinition Spit = new()
    {
        Id = "spit", Name = "Crachat (attaque)", Cost = 4, MinRange = 1, MaxRange = 3,
        Effects = new ICardEffect[] { new AddStatusCardEffect(SpitStatus, PileDestination.Hand) },
    };

    public static readonly CardDefinition Bite = new()
    {
        Id = "bite", Name = "Morsure", Cost = 4, Effects = new ICardEffect[] { new DamageEffect(3) },
    };

    /// <summary>Plaine dégagée de rayon donné.</summary>
    public static HexMap OpenField(int radius = 5)
    {
        var map = new HexMap();
        foreach (HexCoord c in HexCoord.Range(HexCoord.Zero, radius))
        {
            map[c] = new HexCell(HexTerrain.Grass);
        }

        return map;
    }

    public static Combatant Hero(HexCoord position, params CardDefinition[] deck)
        => new(1, "Héros", "hero", Team.Players, 1, 30, 10, position, deck.Length == 0 ? new[] { Strike, Parry, PreparedBlow } : deck, new SeededRandom(1));

    public static Combatant Monster(HexCoord position, int level = 1, int hp = 12, AiProfile? ai = null, params CardDefinition[] deck)
        => new(2, "Monstre", "monster", Team.Monsters, level, hp, 10, position, deck.Length == 0 ? new[] { Bite } : deck, new SeededRandom(2), ai ?? new AiProfile());

    public static CombatSession Start(HexMap map, params Combatant[] combatants)
    {
        var combat = new CombatSession(map, combatants, new CombatRules(), new SeededRandom(7));
        combat.Start();
        return combat;
    }

    public static CardInstance InHand(Combatant combatant, CardDefinition definition)
        => combatant.Cards.Hand.First(c => c.Definition == definition);

    public static List<T> Record<T>(CombatSession combat)
    {
        var list = new List<T>();
        combat.Events.Subscribe<T>(list.Add);
        return list;
    }
}
