using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Progression;

namespace Isekai.Simulation.Town;

/// <summary>
/// L'étal d'un marchand : ce qui reste vraiment en stock au village (<see cref="Market.Stock"/>). Ce qu'on lui
/// vend y reste, jusqu'à ce que quelqu'un l'achète.
/// </summary>
public sealed class MerchantStore
{
    public Inventory Items { get; } = new();

    /// <summary>Remet l'étal en accord avec le stock du village : des artisans ont livré, d'autres clients sont passés.</summary>
    public void Fill(Market market)
    {
        foreach (string id in Items.Items.Keys.Union(market.Goods).ToList())
        {
            int gap = market.Stock(id) - Items.Count(id);
            if (gap > 0)
            {
                Items.Add(id, gap);
            }
            else if (gap < 0)
            {
                Items.TryRemove(id, -gap);
            }
        }
    }

    /// <summary>
    /// Prix d'achat : celui des données, ou une fois et demie la valeur. Cette marge fait vivre le marchand, et
    /// interdit de s'enrichir sans bouger ; d'un village à l'autre, l'écart des prix la dépasse.
    /// </summary>
    public static int PriceOf(int buyPrice, int value) => buyPrice > 0 ? buyPrice : Math.Max(1, (int)Math.Ceiling(value * 1.5));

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
    /// <param name="hero">Sac du héros.</param>
    /// <param name="purse">Sa bourse.</param>
    /// <param name="itemId">Objet vendu.</param>
    /// <param name="count">Quantité.</param>
    /// <param name="total">Prix du tout (<see cref="Market.SaleValue"/>).</param>
    public int Sell(Inventory hero, Purse purse, string itemId, int count, int total)
    {
        if (total <= 0 || !hero.TryRemove(itemId, count))
        {
            return 0;
        }

        Items.Add(itemId, count);
        purse.Earn(total);
        return total;
    }
}
