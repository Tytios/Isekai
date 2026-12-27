using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Hex;

namespace Isekai.Simulation.Combat;

/// <summary>Ce qu'un combat a fait au sol d'une case.</summary>
public enum GroundKind
{
    None,

    /// <summary>En feu : brûle qui y entre et qui y commence son tour ; se propage dans l'herbe.</summary>
    Fire,

    /// <summary>Gelé : on glisse dessus quand on est poussé, et l'eau gelée se traverse.</summary>
    Ice,

    /// <summary>Toile : s'y engager coûte trois pas ; elle brûle d'un coup.</summary>
    Web,

    /// <summary>Gravats : on les enjambe, deux pas au lieu d'un. Ils restent jusqu'au bout.</summary>
    Rubble,

    /// <summary>Ronces : on s'y empêtre comme dans une toile, et elles brûlent aussi bien.</summary>
    Bramble,

    /// <summary>Ambre poisseux : on s'y empêtre aussi, mais le feu n'y prend pas.</summary>
    Amber,
}

/// <summary>État passager d'une case.</summary>
/// <param name="Kind">Ce qu'il y a au sol.</param>
/// <param name="RoundsLeft">Tours de table restants.</param>
public readonly record struct GroundPatch(GroundKind Kind, int RoundsLeft);

/// <summary>
/// État passager du sol pendant un combat (feu, glace, toiles), par-dessus la carte qui, elle, ne change pas.
/// </summary>
/// <remarks>
/// À part de <see cref="HexMap"/> exprès : la carte est partagée entre le vrai combat et ses aperçus,
/// tandis que cette couche se copie (<see cref="Clone"/>). L'état tient en deux petites tables : il se
/// sauvegarde et s'envoie sur le réseau tel quel.
/// </remarks>
public sealed class GroundLayer
{
    private readonly Dictionary<HexCoord, GroundPatch> _patches = new();
    private readonly HashSet<HexCoord> _burnt = new();
    private readonly HashSet<HexCoord> _flooded = new();
    private readonly HashSet<HexCoord> _toppled = new();

    /// <summary>Cases transformées, avec leur état.</summary>
    public IReadOnlyDictionary<HexCoord, GroundPatch> Patches => _patches;

    /// <summary>Cases déjà brûlées : la cendre ne reprend pas feu, un incendie finit donc toujours par s'éteindre.</summary>
    public IReadOnlySet<HexCoord> Burnt => _burnt;

    /// <summary>Cases que l'eau montante a prises. À part des autres états : la glace peut s'y poser, puis fondre.</summary>
    public IReadOnlySet<HexCoord> Flooded => _flooded;

    /// <summary>Rochers renversés : leur case est libre désormais.</summary>
    public IReadOnlySet<HexCoord> Toppled => _toppled;

    /// <summary>Rien au sol qui change la marche.</summary>
    public bool IsEmpty => _patches.Count == 0 && _toppled.Count == 0;

    public GroundKind KindAt(HexCoord cell) => _patches.TryGetValue(cell, out GroundPatch patch) ? patch.Kind : GroundKind.None;

    /// <summary>Cases portant cet état, dans un ordre stable (même résultat sur toutes les machines).</summary>
    public List<HexCoord> CellsOf(GroundKind kind)
        => _patches.Where(p => p.Value.Kind == kind).Select(p => p.Key).OrderBy(c => c.Q).ThenBy(c => c.R).ToList();

    internal void Set(HexCoord cell, GroundKind kind, int rounds) => _patches[cell] = new GroundPatch(kind, Math.Max(1, rounds));

    internal void Flood(HexCoord cell) => _flooded.Add(cell);

    internal void Topple(HexCoord cell) => _toppled.Add(cell);

    internal void Drain(HexCoord cell) => _flooded.Remove(cell);

    internal void Clear(HexCoord cell)
    {
        if (_patches.Remove(cell, out GroundPatch patch) && patch.Kind == GroundKind.Fire)
        {
            _burnt.Add(cell);
        }
    }

    internal GroundLayer Clone()
    {
        var copy = new GroundLayer();
        foreach ((HexCoord cell, GroundPatch patch) in _patches)
        {
            copy._patches[cell] = patch;
        }

        copy._burnt.UnionWith(_burnt);
        copy._flooded.UnionWith(_flooded);
        copy._toppled.UnionWith(_toppled);
        return copy;
    }
}
