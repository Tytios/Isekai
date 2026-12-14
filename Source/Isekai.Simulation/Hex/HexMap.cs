using System.Collections.Generic;
using System.Linq;

namespace Isekai.Simulation.Hex;

/// <summary>
/// Carte hexagonale : l'ensemble des cases existantes et leur contenu.
/// </summary>
/// <remarks>
/// Stockée dans un dictionnaire plutôt qu'un tableau : une carte peut avoir n'importe quelle
/// forme (zone de combat circulaire, morceau de chunk…), et une case absente est simplement
/// hors de la carte. Sert aussi bien au monde qu'à l'extrait de terrain d'un combat.
/// </remarks>
public sealed class HexMap
{
    private readonly Dictionary<HexCoord, HexCell> _cells = new();

    /// <summary>Nombre de cases de la carte.</summary>
    public int Count => _cells.Count;

    /// <summary>Toutes les coordonnées de la carte.</summary>
    public IEnumerable<HexCoord> Coords => _cells.Keys;

    /// <summary>Toutes les cases avec leur contenu.</summary>
    public IEnumerable<KeyValuePair<HexCoord, HexCell>> Cells => _cells;

    public HexCell this[HexCoord coord]
    {
        get => _cells[coord];
        set => _cells[coord] = value;
    }

    public bool Contains(HexCoord coord) => _cells.ContainsKey(coord);

    /// <summary>Retire une case (déchargement d'un chunk).</summary>
    public bool Remove(HexCoord coord) => _cells.Remove(coord);

    public bool TryGet(HexCoord coord, out HexCell cell) => _cells.TryGetValue(coord, out cell);

    /// <summary>
    /// Vrai (par défaut) si le décor bloque le passage, comme sur une carte de combat. Faux sur la
    /// carte du monde : une grande dalle de forêt se traverse (le combat qui s'y déclenche aura
    /// ses arbres), seule l'eau arrête la marche.
    /// </summary>
    public bool FeaturesBlockMovement { get; init; } = true;

    /// <summary>Vrai si la case existe et qu'on peut s'y tenir.</summary>
    public bool IsWalkable(HexCoord coord)
        => _cells.TryGetValue(coord, out HexCell cell) && (FeaturesBlockMovement ? cell.IsWalkable : cell.Terrain != HexTerrain.Water);

    /// <summary>Vrai si la case existe et bloque la vue.</summary>
    public bool BlocksSight(HexCoord coord) => _cells.TryGetValue(coord, out HexCell cell) && cell.BlocksSight;

    /// <summary>
    /// Copie de la zone de rayon <paramref name="radius"/> autour de <paramref name="center"/>.
    /// C'est l'extrait de terrain réel sur lequel se joue un combat (notes de conception §8.1).
    /// </summary>
    public HexMap Extract(HexCoord center, int radius)
    {
        var extract = new HexMap();
        foreach (HexCoord coord in HexCoord.Range(center, radius))
        {
            if (_cells.TryGetValue(coord, out HexCell cell))
            {
                extract[coord] = cell;
            }
        }

        return extract;
    }

    /// <summary>
    /// Cases praticables du bord de la carte : celles qui ont au moins un voisin hors de la carte.
    /// Sur une carte de combat, ce sont les cases de fuite (notes de conception §8.2).
    /// </summary>
    public IEnumerable<HexCoord> BorderCells()
        => _cells.Keys.Where(c => IsWalkable(c) && c.Neighbors().Any(n => !_cells.ContainsKey(n)));
}
