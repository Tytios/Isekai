using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;

namespace Isekai.Simulation.Combat;

/// <summary>Une bonne place que seul l'œil du métier repère : de là, ce rocher ou cet arbre fait bien plus de dégâts.</summary>
/// <param name="Anchor">Le rocher ou l'arbre, sur une case voisine.</param>
public sealed record TradeSpot(HexCoord Anchor);

/// <summary>
/// Le métier au combat (demande de l'auteur du 30/12/2026) : le mineur voit où pousser le rocher, le bûcheron où entailler
/// l'arbre. Il faut venir se placer sur la case, puis payer le geste.
/// </summary>
public sealed partial class CombatSession
{
    /// <summary>Niveau de métier à partir duquel on repère ces places.</summary>
    public const int TradeEyeLevel = 3;

    /// <summary>Un arbre qui tombe couvre autant de cases, en plus de la sienne.</summary>
    public const int TreeReach = 3;

    private readonly Dictionary<HexCoord, TradeSpot> _tradeSpots = new();

    /// <summary>Les bonnes places, par case. Elles disparaissent avec leur rocher ou leur arbre.</summary>
    public IReadOnlyDictionary<HexCoord, TradeSpot> TradeSpots => _tradeSpots;

    public void MarkSpot(HexCoord cell, HexCoord anchor) => _tradeSpots[cell] = new TradeSpot(anchor);

    /// <summary>Y a-t-il encore un arbre debout sur cette case ?</summary>
    public bool IsTree(HexCoord cell) => Arena.TryGet(cell, out HexCell content) && content.Feature == HexFeature.Trees && !Ground.Toppled.Contains(cell);

    /// <summary>Est-on à la bonne place pour ce rocher ou cet arbre ?</summary>
    public bool IsWellPlaced(HexCoord from, HexCoord anchor) => _tradeSpots.TryGetValue(from, out TradeSpot? spot) && spot.Anchor == anchor;

    /// <summary>
    /// Une bonne place pour ce métier, à quelques pas du héros et tournée vers le terrain : ce qu'on renverse doit avoir de
    /// la place pour tomber sur quelqu'un.
    /// </summary>
    public (HexCoord Cell, HexCoord Anchor)? FindTradeSpot(Combatant finder, HexFeature feature, IRandom random)
    {
        HashSet<HexCoord> near = CellsWithin(finder, FarthestLitter).Keys.Where(c => c.DistanceTo(finder.Position) >= NearestLitter && !IsOccupied(c) && !_litter.ContainsKey(c)).ToHashSet();
        List<Combatant> foes = EnemiesOf(finder).ToList();
        var fits = new List<(HexCoord Cell, HexCoord Anchor, int Rank)>();
        foreach (HexCoord cell in near.OrderBy(c => c.Q).ThenBy(c => c.R))
        {
            foreach (HexCoord anchor in cell.Neighbors().Where(a => feature == HexFeature.Trees ? IsTree(a) : feature == HexFeature.Rock && IsRock(a)))
            {
                IReadOnlyList<HexCoord> path = ForecastTopple(cell, anchor).Path;
                if (path.Count >= 2 && foes.Count > 0)
                {
                    fits.Add((cell, anchor, (foes.Min(f => f.Position.DistanceTo(path[^1])) * 10) + random.Next(0, 15)));
                }
            }
        }

        return fits.Count == 0 ? null : fits.OrderBy(f => f.Rank).Select(f => ((HexCoord, HexCoord)?)(f.Cell, f.Anchor)).First();
    }

    /// <summary>Où tomberait cet arbre : tout droit, par-dessus tout le monde, jusqu'à une butte ou au bord du terrain.</summary>
    private ToppleForecast ForecastFall(HexCoord from, HexCoord tree)
    {
        var path = new List<HexCoord>();
        HexCoord step = tree - from;
        for (HexCoord cell = tree + step; path.Count < TreeReach && Arena.Contains(cell) && HeightDifference(cell, tree) <= 0; cell += step)
        {
            path.Add(cell);
        }

        return new ToppleForecast(tree, path, null, false) { Under = _combatants.Where(c => c.IsActive && path.Contains(c.Position)).OrderBy(c => path.IndexOf(c.Position)).ToList() };
    }

    private void Fell(Combatant actor, HexCoord tree)
    {
        ToppleForecast fall = ForecastFall(actor.Position, tree);
        Ground.Topple(tree);
        Events.Publish(new TreeFelledEvent(actor, tree, fall.Path));
        foreach (Combatant under in fall.Under)
        {
            Harm(under, TerrainHarm.Boulder, BoulderDamage(under));
        }
    }

    private void ForgetSpotsOf(HexCoord anchor)
    {
        foreach (HexCoord cell in _tradeSpots.Where(s => s.Value.Anchor == anchor).Select(s => s.Key).ToList())
        {
            _tradeSpots.Remove(cell);
        }
    }
}
