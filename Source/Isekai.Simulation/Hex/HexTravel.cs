using System;

namespace Isekai.Simulation.Hex;

/// <summary>Règles de marche d'un déplacement, en plus de la carte. Chaque règle absente est la règle ordinaire.</summary>
public readonly record struct HexTravel
{
    /// <summary>Cases interdites (occupées).</summary>
    public Func<HexCoord, bool>? IsBlocked { get; init; }

    /// <summary>Cases ouvertes malgré la carte (eau gelée).</summary>
    public Func<HexCoord, bool>? IsOpen { get; init; }

    /// <summary>Nombre de pas pour entrer dans la case (1 par défaut).</summary>
    public Func<HexCoord, int>? Steps { get; init; }

    /// <summary>Cases à contourner quand un autre chemin n'est pas plus long (feu).</summary>
    public Func<HexCoord, bool>? IsAvoided { get; init; }

    internal bool CanEnter(HexMap map, HexCoord cell) => (map.IsWalkable(cell) || IsOpen?.Invoke(cell) == true) && IsBlocked?.Invoke(cell) != true;

    internal int StepsInto(HexCoord cell) => Steps?.Invoke(cell) ?? 1;
}
