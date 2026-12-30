using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Progression;

namespace Isekai.Simulation.Town;

/// <summary>Le dernier échange avec un marchand, qu'il accepte de défaire tant qu'on est devant lui.</summary>
/// <param name="ItemId">Objet.</param>
/// <param name="Count">Quantité.</param>
/// <param name="Total">Ce qui a été payé, d'un côté ou de l'autre.</param>
/// <param name="Sold">Le héros vendait.</param>
public sealed record Deal(string ItemId, int Count, int Total, bool Sold);

/// <summary>
/// L'étal d'un marchand : ce qui reste vraiment en stock au village (<see cref="Market.Stock"/>). Ce qu'on lui
/// vend y reste, jusqu'à ce que quelqu'un l'achète.
/// </summary>
public sealed class MerchantStore
{
    public Inventory Items { get; } = new();

    /// <summary>Le dernier échange, tant qu'on peut le défaire.</summary>
    public Deal? Last { get; private set; }

    /// <summary>Ce que le héros lui a vendu aujourd'hui, le plus récent d'abord : l'étal à part où l'on peut le racheter.</summary>
    public IReadOnlyList<Deal> Sales => _sales;

    /// <summary>Au-delà, les plus vieilles ventes ne se retrouvent plus dans le tas.</summary>
    public const int MaxSales = 18;

    private readonly List<Deal> _sales = new();
    private int _salesDay;

    /// <summary>Un autre jour : ce qui a été vendu la veille est parti avec le reste de l'étal.</summary>
    public void Open(int day)
    {
        if (day != _salesDay)
        {
            _sales.Clear();
            _salesDay = day;
        }
    }

    /// <summary>Rachète une vente du jour, au prix qu'il en a donné (demande de l'auteur, 30/12/2026).</summary>
    /// <returns>Faux si la bourse est trop légère, ou si quelqu'un d'autre l'a emporté.</returns>
    public bool BuyBack(Deal sale, Inventory hero, Purse purse, Market market)
    {
        if (!_sales.Contains(sale) || Items.Count(sale.ItemId) < sale.Count || !purse.TrySpend(sale.Total))
        {
            return false;
        }

        Items.TryRemove(sale.ItemId, sale.Count);
        hero.Add(sale.ItemId, sale.Count);
        market.Bought(sale.ItemId, sale.Count);
        _sales.Remove(sale);
        Last = null;
        return true;
    }

    /// <summary>Plusieurs exemplaires d'un coup ne font qu'un échange, et se reprennent ensemble.</summary>
    public void Remember(Deal deal) => Last = deal;

    /// <summary>On s'en va : ce qui est fait est fait.</summary>
    public void Settle() => Last = null;

    /// <summary>Défait le dernier échange, au même prix : un clic malheureux ne coûte rien.</summary>
    public bool Undo(Inventory hero, Purse purse, Market market)
    {
        if (Last is not { } deal)
        {
            return false;
        }

        (Inventory from, Inventory to) = deal.Sold ? (Items, hero) : (hero, Items);
        if (from.Count(deal.ItemId) < deal.Count || (deal.Sold && !purse.TrySpend(deal.Total)))
        {
            return false;
        }

        from.TryRemove(deal.ItemId, deal.Count);
        to.Add(deal.ItemId, deal.Count);
        if (deal.Sold)
        {
            _sales.Remove(deal);
            market.Bought(deal.ItemId, deal.Count);
        }
        else
        {
            purse.Earn(deal.Total);
            market.Sold(deal.ItemId, deal.Count);
        }

        Last = null;
        return true;
    }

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
        Last = new Deal(itemId, 1, price, Sold: false);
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
        Last = new Deal(itemId, count, total, Sold: true);
        _sales.Insert(0, Last);
        if (_sales.Count > MaxSales)
        {
            _sales.RemoveAt(MaxSales);
        }

        return total;
    }
}
