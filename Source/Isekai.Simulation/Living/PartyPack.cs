using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Common;
using Isekai.Simulation.Town;

namespace Isekai.Simulation.Living;

/// <summary>
/// Le sac et la bourse d'un groupe d'aventuriers (demande de l'auteur, 30/12/2026). Rien ne sort de nulle part : ils
/// vendent ce qu'ils ont ramassé, au prix du jour, et n'achètent que ce qu'ils peuvent payer.
/// </summary>
/// <remarks>
/// C'est ce qui tient le marché en équilibre : quand les peaux ne valent plus rien, ils les gardent pour la ville
/// d'après ; quand l'étal est cher, ils s'en passent.
/// </remarks>
public sealed class PartyPack
{
    /// <summary>Ce qu'un groupe a en poche quand il se forme.</summary>
    public const int FirstCopper = 60;

    /// <summary>Au-delà, ils laissent le reste sur place.</summary>
    public const int MaxPieces = 40;

    /// <summary>Armes et tenues qu'ils gardent sur eux.</summary>
    public const int MaxGear = 4;

    /// <summary>En dessous de cette part du prix habituel, ils préfèrent garder.</summary>
    public const double WorthSelling = 0.6;

    public string Party { get; init; } = string.Empty;

    public int Copper { get; set; } = FirstCopper;

    public SortedDictionary<string, int> Items { get; init; } = new(StringComparer.Ordinal);

    public List<string> Gear { get; init; } = new();

    public int Pieces() => Items.Values.Sum();

    public void Add(string itemId, int count)
    {
        int room = Math.Min(count, MaxPieces - Pieces());
        if (room > 0)
        {
            Items[itemId] = Items.GetValueOrDefault(itemId) + room;
        }
    }

    /// <summary>Vend pièce par pièce, tant que ça vaut le coup. Renvoie ce que ça rapporte.</summary>
    /// <param name="market">Le marché de la ville.</param>
    /// <param name="priceOf">Valeur ordinaire d'un objet ; 0 : personne n'en veut.</param>
    public int SellAt(Market market, Func<string, int> priceOf)
    {
        int gain = 0;
        foreach (string id in Items.Keys.ToList())
        {
            int value = priceOf(id);
            while (value > 0 && Items.ContainsKey(id) && market.Scarcity(id) >= WorthSelling)
            {
                gain += market.SaleValue(id, value, 1);
                market.Flow(id, 1);
                if (--Items[id] == 0)
                {
                    Items.Remove(id);
                }
            }
        }

        Copper += gain;
        return gain;
    }

    /// <summary>S'équipe à l'étal, sans jamais vider la bourse ; la pièce la plus modeste est revendue à moitié prix.</summary>
    /// <param name="market">Le marché de la ville.</param>
    /// <param name="offers">Ce qui pourrait leur servir.</param>
    /// <param name="random">Leurs goûts.</param>
    public IReadOnlyList<Good> BuyAt(Market market, IEnumerable<Good> offers, IRandom random)
    {
        var bought = new List<Good>();
        List<Good> wanted = offers.Where(g => market.Stock(g.Id) > 0 && !Gear.Contains(g.Id)).OrderBy(g => g.Id, StringComparer.Ordinal).ToList();
        for (int i = 0; i < 2; i++)
        {
            // Un tiers reste toujours en poche : il faut bien manger.
            List<Good> affordable = wanted.Where(g => market.PurchaseValue(g.Id, g.Price, 1) * 3 <= Copper * 2).ToList();
            if (affordable.Count == 0)
            {
                break;
            }

            Good pick = affordable[random.Next(0, affordable.Count)];
            Copper -= market.PurchaseValue(pick.Id, pick.Price, 1);
            market.Flow(pick.Id, -1);
            wanted.Remove(pick);
            Gear.Add(pick.Id);
            bought.Add(pick);
        }

        return bought;
    }

    /// <summary>Revend ce qui est de trop : l'arme d'hier se retrouve sur l'étal.</summary>
    public void ShedAt(Market market, Func<string, int> priceOf)
    {
        while (Gear.Count > MaxGear)
        {
            string worst = Gear.OrderBy(priceOf).ThenBy(g => g, StringComparer.Ordinal).First();
            Gear.Remove(worst);
            Copper += market.SaleValue(worst, priceOf(worst), 1) / 2;
            market.Flow(worst, 1);
        }
    }

    /// <summary>Lit, repas, tournée : l'argent retourne au village.</summary>
    public int LiveWell(int members)
    {
        int spent = Math.Min(Copper, (3 * Math.Max(1, members)) + (Copper / 8));
        Copper -= spent;
        return spent;
    }
}
