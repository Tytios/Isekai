using System;
using System.Collections.Generic;
using System.Linq;

namespace Isekai.Simulation.Town;

/// <summary>Les quatre métaux frappés, du plus humble au plus rare.</summary>
public enum CoinMetal
{
    Copper,
    Silver,
    Gold,
    Platinum,
}

/// <summary>
/// La monnaie. Tout se compte en <b>pièces de cuivre</b> dans une seule valeur entière ; les pièces ne
/// servent qu'à l'affichage : 100 cuivre = 1 argent, 100 argent = 1 or, 1 000 or = 1 platine.
/// </summary>
public static class Coins
{
    public const int Silver = 100;
    public const int Gold = 100 * Silver;
    public const int Platinum = 1000 * Gold;

    /// <summary>Le plus de cuivre qu'une bourse puisse contenir (200 platines), loin de la limite d'un entier.</summary>
    public const int Most = 200 * Platinum;

    /// <summary>Change une somme en pièces, de la plus précieuse à la plus humble, sans les métaux absents.</summary>
    public static IReadOnlyList<(CoinMetal Metal, int Count)> Change(int copper)
    {
        copper = Math.Max(0, copper);
        var coins = new List<(CoinMetal, int)>
        {
            (CoinMetal.Platinum, copper / Platinum),
            (CoinMetal.Gold, copper % Platinum / Gold),
            (CoinMetal.Silver, copper % Gold / Silver),
            (CoinMetal.Copper, copper % Silver),
        };
        coins.RemoveAll(c => c.Item2 == 0);
        return coins.Count > 0 ? coins : new List<(CoinMetal, int)> { (CoinMetal.Copper, 0) };
    }

    /// <summary>« 3 argent 40 cuivre » : pour les phrases.</summary>
    public static string Text(int copper) => string.Join(" ", Change(copper).Select(c => $"{c.Count} {Name(c.Metal)}"));

    /// <summary>« 3a 40c » : pour les coins de case et les boutons.</summary>
    public static string Short(int copper) => string.Join(" ", Change(copper).Select(c => $"{c.Count}{Name(c.Metal)[0]}"));

    public static string Name(CoinMetal metal) => metal switch
    {
        CoinMetal.Platinum => "platine",
        CoinMetal.Gold => "or",
        CoinMetal.Silver => "argent",
        _ => "cuivre",
    };
}
