using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.World;

namespace Isekai.Simulation.Network;

/// <summary>Une carte, telle qu'on la retrouve d'un ordinateur à l'autre.</summary>
public sealed record CardSheet(string Id, int Level = 1, bool Dead = false, string? Trait = null)
{
    public static CardSheet Of(CardDefinition card) => new(card.Id, card.Level, card.IsDead, card.Trait?.Id);
}

/// <summary>Une chose qui traîne sur une case.</summary>
public sealed record LitterSheet(int Q, int R, CardSheet Card);

/// <summary>L'arme dans le dos d'un combattant, avec ses cartes dans l'ordre de la pioche.</summary>
public sealed record ReserveSheet(string Name, List<CardSheet> Deck, int Power, int SpellPower, int CritChance, List<string> Combos, Flourish Flourish = Flourish.None, bool TwoBlades = false)
{
    public static ReserveSheet Of(WeaponSet set) => new(set.Name, set.Cards.DrawPile.Concat(set.Cards.Stances).Select(card => CardSheet.Of(card.Definition)).ToList(), set.Power, set.SpellPower, set.CritChance, set.Combos.Select(c => c.Id).ToList(), set.Flourish, set.HasTwoBlades);

    public WeaponSet? Build(Func<CardSheet, CardDefinition?> card, Func<string, ComboDefinition?> combo, IRandom shuffle)
    {
        List<CardDefinition?> deck = Deck.Select(card).ToList();
        List<ComboDefinition?> combos = Combos.Select(combo).ToList();
        return deck.Contains(null) || combos.Contains(null) ? null : new WeaponSet(Name, new CardPiles(deck!, shuffle)) { Power = Power, SpellPower = SpellPower, CritChance = CritChance, Combos = combos!, Flourish = Flourish, HasTwoBlades = TwoBlades };
    }
}

/// <summary>Un combattant avant le premier tour. Sa pioche est déjà mélangée : elle s'envoie dans l'ordre.</summary>
public sealed record FighterSheet(int Id, string Name, string Type, Team Team, int Level, int MaxHp, int Hp, int DecisionPoints, int Q, int R, List<CardSheet> Deck, List<CardSheet> Belt, List<string> Combos, AiProfile? Ai)
{
    public int KeptDecisionPoints { get; init; }

    public int Pace { get; init; } = 3;

    public string HeldName { get; init; } = string.Empty;

    public Flourish HeldFlourish { get; init; }

    public ReserveSheet? Reserve { get; init; }

    public Perks Perks { get; init; } = Perks.None;

    public int Power { get; init; }

    public int Mastery { get; init; }

    public int WeaponPower { get; init; }

    public int SpellPower { get; init; }

    public int? Mana { get; init; }

    public int CritChance { get; init; }

    public int Armor { get; init; }

    public bool FromShadow { get; init; }

    public bool IsLeader { get; init; }

    public bool IsHeavy { get; init; }

    public bool IsFireproof { get; init; }

    public bool WalksWebs { get; init; }

    public bool FollowsCaptain { get; init; }

    public bool HasTwoBlades { get; init; }

    public static FighterSheet Of(Combatant c) => new(c.Id, c.Name, c.DefinitionId, c.Team, c.Level, c.MaxHp, c.Hp, c.BaseDecisionPoints, c.Position.Q, c.Position.R,
        c.Cards.DrawPile.Concat(c.Cards.Stances).Select(card => CardSheet.Of(card.Definition)).ToList(), c.Cards.Belt.Select(card => CardSheet.Of(card.Definition)).ToList(), c.Combos.Select(combo => combo.Id).ToList(), c.Ai)
    {
        KeptDecisionPoints = c.KeptDecisionPoints,
        Pace = c.Pace,
        HeldName = c.HeldName,
        HeldFlourish = c.HeldFlourish,
        Reserve = c.Reserve is { } reserve ? ReserveSheet.Of(reserve) : null,
        Perks = c.Perks,
        Power = c.Power,
        Mastery = c.Mastery,
        WeaponPower = c.WeaponPower,
        SpellPower = c.SpellPower,
        Mana = c.Mana,
        CritChance = c.CritChance,
        Armor = c.Armor,
        FromShadow = c.FromShadow,
        IsLeader = c.IsLeader,
        IsHeavy = c.IsHeavy,
        IsFireproof = c.IsFireproof,
        WalksWebs = c.WalksWebs,
        FollowsCaptain = c.FollowsCaptain,
        HasTwoBlades = c.HasTwoBlades,
    };

    /// <summary>Le même combattant ici, ou <c>null</c> si ce jeu ne connaît pas l'une de ses cartes.</summary>
    /// <param name="card">Retrouve une carte.</param>
    /// <param name="combo">Retrouve un enchaînement.</param>
    /// <param name="shuffle">Mélange sa pioche ; sans lui, elle est prise dans l'ordre reçu.</param>
    public Combatant? Build(Func<CardSheet, CardDefinition?> card, Func<string, ComboDefinition?> combo, IRandom? shuffle = null)
    {
        List<CardDefinition?> deck = Deck.Select(card).ToList(), belt = Belt.Select(card).ToList();
        List<ComboDefinition?> combos = Combos.Select(combo).ToList();
        if (deck.Contains(null) || belt.Contains(null) || combos.Contains(null))
        {
            return null;
        }

        var built = new Combatant(Id, Name, Type, Team, Level, MaxHp, DecisionPoints, new HexCoord(Q, R), deck!, shuffle ?? AsDealt.Instance, Ai, Hp)
        {
            KeptDecisionPoints = KeptDecisionPoints,
            Pace = Pace,
            Power = Power,
            Mastery = Mastery,
            WeaponPower = WeaponPower,
            SpellPower = SpellPower,
            Mana = Mana,
            CritChance = CritChance,
            Armor = Armor,
            FromShadow = FromShadow,
            IsLeader = IsLeader,
            IsHeavy = IsHeavy,
            IsFireproof = IsFireproof,
            WalksWebs = WalksWebs,
            FollowsCaptain = FollowsCaptain,
            HasTwoBlades = HasTwoBlades,
            Combos = combos!,
            HeldName = HeldName,
            HeldFlourish = HeldFlourish,
            Perks = Perks,
        };
        built.Reserve = Reserve?.Build(card, combo, shuffle ?? AsDealt.Instance);
        if (Reserve is not null && built.Reserve is null)
        {
            return null;
        }

        built.Cards.SetBelt(belt!);
        return built;
    }

    /// <summary>« Mélange » qui ne change rien : la pioche arrive déjà mélangée.</summary>
    private sealed class AsDealt : IRandom
    {
        public static readonly AsDealt Instance = new();

        public int Next(int minInclusive, int maxExclusive) => maxExclusive - 1;
    }
}

/// <summary>Tout ce qu'il faut pour rejouer un combat à l'identique : le terrain, les combattants dans l'ordre, la graine.</summary>
/// <param name="Cells">Terrain affiché, décor compris : cinq nombres par case (q, r, sol, élément, hauteur).</param>
/// <param name="Radius">Rayon où l'on se bat.</param>
/// <param name="Place">Genre d'endroit (aspect du sol).</param>
/// <param name="Seed">Graine du combat (pioche, critiques).</param>
/// <param name="Fighters">Combattants, dans l'ordre de jeu.</param>
/// <param name="Wind">Vent (<c>null</c> : aucun).</param>
/// <param name="GrassBurns">L'herbe prend feu.</param>
/// <param name="Damp">Il pleut ou il neige : le feu ne court pas.</param>
/// <param name="Goal">But du combat, s'il en a un.</param>
/// <param name="Waves">Ceux qui attendent hors du terrain, vague par vague.</param>
/// <param name="Master">Le maître du donjon, si c'est à lui qu'on a affaire.</param>
/// <param name="Rule">Ce que la salle impose à tous.</param>
/// <param name="Litter">Ce qui traîne, à ramasser.</param>
/// <param name="Spots">Les bonnes places des métiers : quatre nombres chacune (la case, puis l'arbre ou le rocher).</param>
public sealed record FightSheet(List<int> Cells, int Radius, ArenaPlace Place, int Seed, List<FighterSheet> Fighters, HexDirection? Wind, bool GrassBurns, bool Damp = false, FightGoal? Goal = null, List<List<FighterSheet>>? Waves = null, MasterPlan? Master = null, RoomRule Rule = RoomRule.None, List<LitterSheet>? Litter = null, List<int>? Spots = null)
{
    private const int NumbersPerCell = 5;

    public static FightSheet Of(CombatSession session, HexMap display, int radius, ArenaPlace place, int seed) => new(
        display.Cells.SelectMany(c => new[] { c.Key.Q, c.Key.R, (int)c.Value.Terrain, (int)c.Value.Feature, c.Value.Height }).ToList(),
        radius, place, seed, session.Combatants.Select(FighterSheet.Of).ToList(), session.Wind, session.GrassBurns, session.Damp, session.Goal, session.Waves.Count == 0 ? null : session.Waves.Select(w => w.Select(FighterSheet.Of).ToList()).ToList(), session.Master, session.Rule,
        session.Litter.OrderBy(l => l.Key.Q).ThenBy(l => l.Key.R).Select(l => new LitterSheet(l.Key.Q, l.Key.R, CardSheet.Of(l.Value.Definition))).ToList(),
        session.TradeSpots.OrderBy(t => t.Key.Q).ThenBy(t => t.Key.R).SelectMany(t => new[] { t.Key.Q, t.Key.R, t.Value.Anchor.Q, t.Value.Anchor.R }).ToList());

    /// <summary>Le terrain affiché, décor compris.</summary>
    public HexMap Display()
    {
        var map = new HexMap();
        for (int i = 0; i + NumbersPerCell <= Cells.Count; i += NumbersPerCell)
        {
            map[new HexCoord(Cells[i], Cells[i + 1])] = new HexCell((HexTerrain)Cells[i + 2], (HexFeature)Cells[i + 3], Cells[i + 4]);
        }

        return map;
    }

    /// <summary>Le même combat ici, pas encore commencé ; <c>null</c> si ce jeu ne connaît pas tout ce qu'il contient.</summary>
    public CombatSession? Build(CombatRules rules, Func<CardSheet, CardDefinition?> card, Func<string, ComboDefinition?> combo)
    {
        List<Combatant?> fighters = Fighters.Select(f => f.Build(card, combo)).ToList();
        List<List<Combatant?>> waves = (Waves ?? new()).Select(w => w.Select(f => f.Build(card, combo)).ToList()).ToList();
        List<(LitterSheet Sheet, CardDefinition? Card)> litter = (Litter ?? new()).Select(l => (l, card(l.Card))).ToList();
        if (fighters.Contains(null) || fighters.Count < 2 || waves.Any(w => w.Contains(null)) || litter.Any(l => l.Card is null))
        {
            return null;
        }

        var session = new CombatSession(Display().Extract(HexCoord.Zero, Radius), fighters!, rules, new SeededRandom(Seed))
        {
            Wind = Wind, GrassBurns = GrassBurns, Damp = Damp, Goal = Goal, Master = Master, Rule = Rule, Waves = waves.Select(w => (IReadOnlyList<Combatant>)w.OfType<Combatant>().ToList()).ToList(),
        };
        litter.ForEach(l => session.Drop(new HexCoord(l.Sheet.Q, l.Sheet.R), l.Card!));
        for (int i = 0; Spots is not null && i + 3 < Spots.Count; i += 4)
        {
            session.MarkSpot(new HexCoord(Spots[i], Spots[i + 1]), new HexCoord(Spots[i + 2], Spots[i + 3]));
        }

        return session;
    }
}
