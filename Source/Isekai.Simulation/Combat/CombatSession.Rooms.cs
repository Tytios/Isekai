using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Hex;

namespace Isekai.Simulation.Combat;

/// <summary>Ce qu'une salle de donjon impose à tous ceux qui s'y battent.</summary>
/// <remarks>Le numéro part chez l'autre joueur : une valeur nouvelle s'ajoute à la fin.</remarks>
public enum RoomRule
{
    None,

    /// <summary>L'eau monte d'un cran par tour de table : il ne reste à la fin que le dallage surélevé.</summary>
    Tide,

    /// <summary>On ne vise que ce qui est éclairé. Les braseros s'allument quand on passe à côté.</summary>
    Dark,

    /// <summary>Un éboulis : des gravats dès le départ, on trébuche en allant au contact.</summary>
    Rubble,

    /// <summary>Tendue de soie : des toiles dès le départ. Elles arrêtent tout le monde, sauf leurs propriétaires, et brûlent.</summary>
    Webs,

    /// <summary>Une fournaise : à chaque tour de table des braises tombent, annoncées un tour d'avance.</summary>
    Embers,
}

/// <summary>L'eau vient de prendre ces cases.</summary>
public sealed record WaterRoseEvent(IReadOnlyList<HexCoord> Cells);

/// <summary>Le courant a rejeté quelqu'un sur la case sèche la plus proche.</summary>
public sealed record SweptAwayEvent(Combatant Combatant, HexCoord Cell);

/// <summary>Un brasero s'allume, et ne s'éteint plus.</summary>
public sealed record BrazierLitEvent(HexCoord Cell, Combatant By);

/// <summary>
/// Les salles qui ont leur propre règle. Aucun hasard : l'eau prend toujours les mêmes cases, annoncées un tour d'avance,
/// et la lumière se lit sur la carte. L'autre joueur, qui rejoue les mêmes gestes, voit donc la même salle.
/// </summary>
public sealed partial class CombatSession
{
    /// <summary>Premier tour de table où l'eau prend des cases.</summary>
    public const int FirstTideRound = 3;

    /// <summary>Portée de la lanterne que chaque héros porte à la ceinture.</summary>
    public const int LanternReach = 2;

    /// <summary>Portée d'un brasero allumé.</summary>
    public const int BrazierReach = 3;

    private readonly HashSet<HexCoord> _lit = new();

    public RoomRule Rule { get; init; }

    // ───────────────────────────── L'eau qui monte ─────────────────────────────

    /// <summary>De l'eau, celle de la carte ou celle qui est montée.</summary>
    public bool IsWater(HexCoord cell) => Ground.Flooded.Contains(cell) || (Arena.TryGet(cell, out HexCell content) && content.Terrain == HexTerrain.Water);

    /// <summary>Cases que l'eau prendra au prochain tour de table (vide : elle ne montera plus, ou pas encore).</summary>
    /// <remarks>Du bord vers le centre, une couronne à la fois ; ce qui est surélevé reste sec.</remarks>
    public IReadOnlyList<HexCoord> NextFlood()
    {
        if (Rule != RoomRule.Tide || Round + 1 < FirstTideRound)
        {
            return Array.Empty<HexCoord>();
        }

        List<HexCoord> low = Arena.Coords.Where(c => HeightOf(c) == 0 && !IsWater(c)).ToList();
        int edge = low.Select(c => c.DistanceTo(HexCoord.Zero)).DefaultIfEmpty(0).Max();
        return low.Where(c => c.DistanceTo(HexCoord.Zero) == edge).OrderBy(c => c.Q).ThenBy(c => c.R).ToList();
    }

    /// <summary>
    /// L'eau gagne une couronne. Elle n'emprisonne jamais personne : qui s'y trouve encore est rejeté sur la case sèche la
    /// plus proche, et il lui manquera des PD.
    /// </summary>
    private void RaiseWater(IReadOnlyList<HexCoord> rising)
    {
        if (rising.Count == 0)
        {
            return;
        }

        foreach (HexCoord cell in rising)
        {
            if (Ground.KindAt(cell) != GroundKind.None)
            {
                SetGround(cell, GroundKind.None, 0);
            }

            Ground.Flood(cell);
        }

        Events.Publish(new WaterRoseEvent(rising));
        foreach (Combatant caught in _combatants.Where(c => c.IsActive && Ground.Flooded.Contains(c.Position)).ToList())
        {
            HexCoord from = caught.Position;
            HexCoord? shore = Arena.Coords.Where(c => CanStand(c) && !IsOccupied(c)).OrderBy(c => c.DistanceTo(from))
                .ThenBy(c => c.DistanceTo(HexCoord.Zero)).ThenBy(c => c.Q).ThenBy(c => c.R).Cast<HexCoord?>().FirstOrDefault();
            if (shore is not { } cell)
            {
                // Plus une place au sec : sa case attendra.
                Ground.Drain(from);
                continue;
            }

            caught.Position = cell;
            caught.LostDecisionPoints = Math.Max(caught.LostDecisionPoints, Rules.SoakedDecisionPoints);
            Events.Publish(new SweptAwayEvent(caught, cell));
            Events.Publish(new CombatantSoakedEvent(caught, Rules.SoakedDecisionPoints));
            if (caught.IsFleeing && !_exitCells.Contains(cell))
            {
                caught.IsFleeing = false;
                Events.Publish(new FleeFailedEvent(caught));
            }
        }
    }

    // ───────────────────────────── Éboulis, soie et braises ─────────────────────────────

    /// <summary>Une case sur tant reçoit une braise, jamais la même deux tours de suite.</summary>
    private const int EmberSpread = 6;

    /// <summary>Ce que la salle a déjà au sol quand on y entre.</summary>
    private void DressRoom()
    {
        GroundKind kind = Rule switch { RoomRule.Rubble => GroundKind.Rubble, RoomRule.Webs => GroundKind.Web, _ => GroundKind.None };
        if (kind == GroundKind.None)
        {
            return;
        }

        foreach (HexCoord cell in Arena.Coords.Where(c => Sown(c, 3) && !IsOccupied(c) && CanStand(c) && !IsWater(c)).OrderBy(c => c.Q).ThenBy(c => c.R).ToList())
        {
            // Tendue depuis des années : cette soie-là ne se défait pas toute seule.
            SetGround(cell, kind, int.MaxValue);
        }
    }

    /// <summary>Cases où tomberont des braises au prochain tour de table.</summary>
    public IReadOnlyList<HexCoord> NextEmbers()
        => Rule != RoomRule.Embers || Round < 1 ? Array.Empty<HexCoord>()
            : Arena.Coords.Where(c => Sown(new HexCoord(c.Q + Round, c.R + (2 * Round)), EmberSpread) && CanStand(c) && !IsWater(c)).OrderBy(c => c.Q).ThenBy(c => c.R).ToList();

    private void DropEmbers(IReadOnlyList<HexCoord> falling)
    {
        foreach (HexCoord cell in falling)
        {
            SetGround(cell, GroundKind.Fire, 1);
        }
    }

    // ───────────────────────────── La salle sans lumière ─────────────────────────────

    /// <summary>Braseros allumés.</summary>
    public IReadOnlySet<HexCoord> LitBraziers => _lit;

    /// <summary>Cette case est-elle éclairée : par une lanterne, un brasero allumé, ou un feu tout proche ?</summary>
    public bool IsLit(HexCoord cell)
        => Rule != RoomRule.Dark
            || _combatants.Any(c => c.IsActive && c.Team == Team.Players && c.Position.DistanceTo(cell) <= LanternReach)
            || _lit.Any(b => b.DistanceTo(cell) <= BrazierReach)
            || Ground.Patches.Any(p => p.Value.Kind == GroundKind.Fire && p.Key.DistanceTo(cell) <= 1);

    /// <summary>
    /// Les héros voient-ils ce combattant ? Ceux qui vivent là n'ont pas besoin de lumière ; mais qui frappe se montre,
    /// jusqu'à son prochain tour.
    /// </summary>
    public bool IsSeen(Combatant combatant) => combatant.Team == Team.Players || combatant.GaveItselfAway || IsLit(combatant.Position);

    /// <summary>Depuis cette case, un héros verrait-il sa cible ? Sa lanterne marche avec lui.</summary>
    private bool SeesFrom(HexCoord from, Combatant target) => Rule != RoomRule.Dark || IsSeen(target) || from.DistanceTo(target.Position) <= LanternReach;

    /// <summary>Le feu passe de la lanterne aux braseros qu'on longe.</summary>
    private void KindleAround(Combatant bearer)
    {
        if (Rule != RoomRule.Dark || bearer.Team != Team.Players || !bearer.IsActive)
        {
            return;
        }

        foreach (HexCoord cell in bearer.Position.Neighbors().Where(c => Arena.TryGet(c, out HexCell content) && content.Feature == HexFeature.Brazier && _lit.Add(c)))
        {
            Events.Publish(new BrazierLitEvent(cell, bearer));
        }
    }
}
