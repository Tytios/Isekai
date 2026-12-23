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
