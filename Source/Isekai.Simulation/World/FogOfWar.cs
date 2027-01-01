using System.Collections.Generic;
using Isekai.Simulation.Hex;

namespace Isekai.Simulation.World;

/// <summary>État d'une case pour le joueur.</summary>
public enum CellVisibility : byte
{
    /// <summary>Jamais vue : rien n'est connu.</summary>
    Unexplored,

    /// <summary>Déjà vue : le terrain est connu, mais pas ce qui s'y trouve maintenant (monstres cachés).</summary>
    Explored,

    /// <summary>Vue en ce moment.</summary>
    Visible,
}

/// <summary>
/// Brouillard de guerre (notes de conception §5) : ce que le joueur a déjà exploré et ce qu'il
/// voit en ce moment.
/// </summary>
/// <remarks>
/// <para>
/// La vision suit les mêmes règles que la perception des monstres : une distance maximale et la
/// ligne de vue (arbres, collines et rochers cachent ce qu'il y a derrière). L'obstacle lui-même
/// reste visible : on voit le bosquet, pas ce qu'il cache.
/// </para>
/// <para>
/// L'affichage lit cet état et le copie dans une texture par chunk (un pixel par case) lue par
/// un shader : aucun objet par case.
/// </para>
/// </remarks>
public sealed class FogOfWar
{
    private readonly HexMap _map;
    private readonly HashSet<HexCoord> _explored = new();
    private readonly HashSet<HexCoord> _visible = new();
    private readonly HashSet<HexCoord> _alwaysVisible = new();

    public FogOfWar(HexMap map) => _map = map;

    /// <summary>Cases déjà vues au moins une fois (les cases visibles en font partie).</summary>
    public IReadOnlySet<HexCoord> Explored => _explored;

    /// <summary>Cases vues en ce moment.</summary>
    public IReadOnlySet<HexCoord> Visible => _visible;

    public CellVisibility StateOf(HexCoord cell)
        => _visible.Contains(cell) ? CellVisibility.Visible
            : _explored.Contains(cell) ? CellVisibility.Explored
            : CellVisibility.Unexplored;

    public bool IsVisible(HexCoord cell) => _visible.Contains(cell);

    /// <summary>
    /// Zones toujours visibles une fois connues (plus tard : villes et villages, §5). Elles sont
    /// aussi marquées comme explorées.
    /// </summary>
    public void AddAlwaysVisible(IEnumerable<HexCoord> cells)
    {
        foreach (HexCoord cell in cells)
        {
            if (_map.Contains(cell))
            {
                _alwaysVisible.Add(cell);
                _explored.Add(cell);
                _visible.Add(cell);
            }
        }
    }

    /// <summary>
    /// Se souvient de cases vues lors d'une partie précédente, chargées ou non en ce moment.
    /// </summary>
    public void Remember(IEnumerable<HexCoord> cells) => _explored.UnionWith(cells);

    /// <summary>
    /// Recalcule ce que voit un observateur placé en <paramref name="viewer"/>, avec une vue de
    /// <paramref name="radius"/> cases. Les cases vues deviennent explorées pour toujours.
    /// </summary>
    /// <param name="viewer">Où est l'observateur.</param>
    /// <param name="radius">Portée, en cases.</param>
    /// <param name="above">D'en haut (butte, grand repère) : ni arbre ni colline n'arrête le regard.</param>
    /// <param name="hidden">Cases qu'on ne distingue pas de là : il faudra y aller.</param>
    /// <returns>Vrai si l'état d'au moins une case a changé (l'affichage doit être rafraîchi).</returns>
    public bool Update(HexCoord viewer, int radius, bool above = false, IReadOnlySet<HexCoord>? hidden = null)
    {
        var visible = new HashSet<HexCoord>(_alwaysVisible);
        foreach (HexCoord cell in HexCoord.Range(viewer, radius))
        {
            if (_map.Contains(cell) && hidden?.Contains(cell) != true && (above || HexPathfinder.HasLineOfSight(_map, viewer, cell)))
            {
                visible.Add(cell);
            }
        }

        return Replace(visible);
    }

    /// <summary>
    /// Rend visibles des cases en plus de la vision actuelle, jusqu'au prochain
    /// <see cref="Update"/>. Sert pour le combat : tout le terrain du combat est connu.
    /// </summary>
    /// <returns>Vrai si l'état d'au moins une case a changé.</returns>
    public bool Reveal(IEnumerable<HexCoord> cells)
    {
        var visible = new HashSet<HexCoord>(_visible);
        foreach (HexCoord cell in cells)
        {
            if (_map.Contains(cell))
            {
                visible.Add(cell);
            }
        }

        return Replace(visible);
    }

    private bool Replace(HashSet<HexCoord> visible)
    {
        bool changed = !visible.SetEquals(_visible);
        _visible.Clear();
        _visible.UnionWith(visible);
        foreach (HexCoord cell in visible)
        {
            changed |= _explored.Add(cell);
        }

        return changed;
    }
}
