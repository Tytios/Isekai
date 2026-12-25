using System.Collections.Generic;
using Isekai.Simulation.Hex;

namespace Isekai.Simulation.Combat;

/// <summary>Ce qui arrête un combattant poussé.</summary>
public enum PushEnd
{
    /// <summary>Rien : il a reculé d'autant de cases que prévu.</summary>
    Free,

    /// <summary>Un arbre, un rocher, une souche ou le flanc d'une butte : il s'y cogne.</summary>
    Wall,

    /// <summary>Un autre combattant : les deux se cognent.</summary>
    Fighter,

    /// <summary>Il tombe d'une butte.</summary>
    Fall,

    /// <summary>L'eau : il y bascule et regagne la rive, trempé.</summary>
    Water,

    /// <summary>Le bord du terrain.</summary>
    Edge,

    /// <summary>Trop lourd : il n'a pas bougé.</summary>
    Held,
}

/// <summary>Issue exacte d'une poussée, calculée avant de l'appliquer (aperçu, IA, règle : le même calcul).</summary>
/// <param name="Path">Cases parcourues en reculant (vide s'il ne bouge pas).</param>
/// <param name="End">Ce qui l'arrête.</param>
/// <param name="Damage">Dégâts du choc ou de la chute, pour celui qu'on pousse.</param>
/// <param name="Struck">Le combattant percuté.</param>
public sealed record PushForecast(IReadOnlyList<HexCoord> Path, PushEnd End, int Damage = 0, Combatant? Struck = null);
