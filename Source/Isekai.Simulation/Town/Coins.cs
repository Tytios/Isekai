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

    /// <summary>
    /// Le caractère qui dessine une pièce. Ces quatre signes n'existent que dans la police du jeu
    /// (<c>Assets/Fonts/coins.ttf</c>, rangés dans le même ordre que <see cref="CoinMetal"/>).
    /// </summary>
    public static char Sign(CoinMetal metal) => (char)(0xE000 + (int)metal);

    /// <summary>« 3 (pièce d'argent) 40 (pièce de cuivre) » : pour les phrases. Jamais le nom des métaux.</summary>
    public static string Text(int copper) => string.Join(" ", Change(copper).Select(c => $"{c.Count}{Sign(c.Metal)}"));

    /// <summary>La même somme sans espaces : pour les coins de case.</summary>
    public static string Short(int copper) => string.Concat(Change(copper).Select(c => $"{c.Count}{Sign(c.Metal)}"));
}
