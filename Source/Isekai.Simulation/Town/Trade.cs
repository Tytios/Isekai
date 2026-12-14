using System;
using System.Collections.Generic;
using Isekai.Simulation.Progression;

namespace Isekai.Simulation.Town;

/// <summary>La bourse du héros (monnaie provisoire : les couronnes).</summary>
public sealed class Purse
{
    public Purse(int gold = 0) => Gold = Math.Max(0, gold);

    public int Gold { get; private set; }

    public void Earn(int amount) => Gold += Math.Max(0, amount);

    /// <summary>Paie si la bourse contient assez ; sinon ne change rien.</summary>
    public bool TrySpend(int amount)
    {
        if (amount < 0 || Gold < amount)
        {
            return false;
        }

        Gold -= amount;
        return true;
    }
}

/// <summary>
/// Le marchand du village : il rachète le butin au prix de chaque objet (défini dans ses données).
/// </summary>
/// <remarks>
/// Pas encore d'achat : les consommables (nourriture qui récupère de la fatigue, §7.8) et
/// l'artisanat viendront plus tard. Un objet sans prix (0) n'intéresse pas le marchand.
/// </remarks>
public static class Merchant
{
    /// <summary>Vend <paramref name="count"/> exemplaires d'un objet ; renvoie l'or gagné (0 si refusé).</summary>
    public static int Sell(Inventory inventory, Purse purse, string itemId, int count, IReadOnlyDictionary<string, int> prices)
    {
        if (!prices.TryGetValue(itemId, out int price) || price <= 0 || !inventory.TryRemove(itemId, count))
        {
            return 0;
        }

        int gold = price * count;
        purse.Earn(gold);
        return gold;
    }
}

/// <summary>L'auberge : le seul repos complet (le campement ne remonte pas toute l'endurance, §7.8).</summary>
public static class Inn
{
    /// <summary>Le héros a-t-il besoin de dormir (PV ou endurance incomplets) ?</summary>
    public static bool NeedsRest(int hp, int maxHp, Stamina stamina) => hp < maxHp || stamina.Current < stamina.Max;

    /// <summary>
    /// Paie la chambre et repose complètement le héros. Renvoie les PV après le repos, ou
    /// <c>null</c> si la bourse est trop légère (rien n'est changé).
    /// </summary>
    public static int? Rest(int maxHp, Stamina stamina, Purse purse, int price)
    {
        if (!purse.TrySpend(price))
        {
            return null;
        }

        stamina.RestFully();
        return maxHp;
    }
}

/// <summary>
/// Pénalité de mort (question ouverte §13, tranchée pour le prototype) : le héros se réveille au
/// village, PV pleins, mais perd l'expérience du combat et une part de sa bourse. Sac, cartes et
/// quêtes sont conservés : la mort coûte, sans ruiner des heures de progression.
/// </summary>
public static class DeathPenalty
{
    /// <summary>Part de la bourse perdue à la mort.</summary>
    public const float GoldLossRatio = 0.25f;

    /// <summary>Retire et renvoie les couronnes perdues (arrondi à l'unité inférieure).</summary>
    public static int Apply(Purse purse)
    {
        int lost = (int)MathF.Floor(purse.Gold * GoldLossRatio);
        purse.TrySpend(lost);
        return lost;
    }
}

/// <summary>Les achats chez le marchand du village (consommables, kit de campement…).</summary>
public static class Shop
{
    /// <summary>Achète <paramref name="count"/> exemplaires si la bourse le permet ; renvoie le prix payé (0 si refusé).</summary>
    public static int Buy(Inventory inventory, Purse purse, string itemId, int count, int unitPrice)
    {
        if (count <= 0 || unitPrice <= 0 || !purse.TrySpend(unitPrice * count))
        {
            return 0;
        }

        inventory.Add(itemId, count);
        return unitPrice * count;
    }
}
