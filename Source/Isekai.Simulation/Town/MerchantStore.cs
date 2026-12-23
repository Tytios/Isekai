using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Progression;

namespace Isekai.Simulation.Town;

/// <summary>
/// L'étal d'un marchand : son propre inventaire. Ce qu'on lui vend y reste et peut être racheté ;
/// ses marchandises courantes reviennent chaque matin.
/// </summary>
public sealed class MerchantStore
{
    private readonly IReadOnlyDictionary<string, int> _daily;
    private int _day;

    /// <param name="daily">Marchandises courantes et quantité remise à l'étal chaque jour.</param>
    /// <param name="items">Contenu sauvegardé (<c>null</c> : premier étal).</param>
    /// <param name="day">Jour du dernier réassort.</param>
    public MerchantStore(IReadOnlyDictionary<string, int> daily, IReadOnlyDictionary<string, int>? items = null, int day = -1)
    {
        _daily = daily;
        _day = day;
        Items = new Inventory(items);
    }

    public Inventory Items { get; }

    public int Day => _day;

    /// <summary>Un nouveau jour : les marchandises courantes sont complétées, le bric-à-brac racheté diminue de moitié.</summary>
    public void Restock(int day)
    {
        if (day <= _day)
        {
            return;
        }

        foreach ((string id, int count) in Items.Items.Where(kv => !_daily.ContainsKey(kv.Key)).ToList())
        {
            // D'autres clients sont passés (rien ne disparaît au tout premier étal).
            Items.TryRemove(id, (count + 1) / 2);
        }

        foreach ((string id, int count) in _daily)
        {
            Items.Add(id, count - Items.Count(id));
        }

        _day = day;
    }

    /// <summary>Prix d'achat : celui des données, ou deux fois la valeur pour un objet racheté au héros.</summary>
    public static int PriceOf(int buyPrice, int value) => buyPrice > 0 ? buyPrice : Math.Max(1, value * 2);

    /// <summary>Le héros achète un exemplaire ; faux si l'étal est vide ou la bourse trop légère.</summary>
    public bool Buy(Inventory hero, Purse purse, string itemId, int price)
    {
        if (Items.Count(itemId) < 1 || price <= 0 || !purse.TrySpend(price))
        {
            return false;
        }

        Items.TryRemove(itemId, 1);
        hero.Add(itemId, 1);
        return true;
    }

    /// <summary>Le héros vend : les objets passent à l'étal. Renvoie l'or gagné (0 si refusé).</summary>
    public int Sell(Inventory hero, Purse purse, string itemId, int count, int price)
    {
        if (price <= 0 || !hero.TryRemove(itemId, count))
        {
            return 0;
        }

        Items.Add(itemId, count);
        purse.Earn(price * count);
        return price * count;
    }
}
