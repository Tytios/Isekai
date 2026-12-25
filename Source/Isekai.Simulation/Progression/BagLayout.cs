using System;
using System.Collections.Generic;
using System.Linq;

namespace Isekai.Simulation.Progression;

/// <summary>Une pile du sac.</summary>
public sealed record BagPile(string ItemId, int Count);

/// <summary>
/// L'ordre des affaires dans le sac : quelles piles, où, et de combien. L'<see cref="Inventory"/> seul sait
/// ce que le héros possède ; ce rangement n'en est qu'une présentation, remise d'accord à chaque lecture.
/// </summary>
/// <remarks>
/// Pourquoi deux objets : le butin, l'artisanat, les quêtes et le commerce ne s'occupent que de quantités.
/// Aucun n'a à savoir que le joueur a coupé ses herbes en trois.
/// </remarks>
public sealed class BagLayout
{
    private readonly List<BagPile> _piles;

    public BagLayout(IEnumerable<BagPile>? piles = null)
        => _piles = (piles ?? Enumerable.Empty<BagPile>()).Where(p => p.Count > 0 && !string.IsNullOrEmpty(p.ItemId)).ToList();

    /// <summary>
    /// Les piles, accordées au contenu réel : ce qui arrive rejoint la première pile du même objet (ou une
    /// nouvelle, au bout) ; ce qui part quitte la dernière.
    /// </summary>
    public IReadOnlyList<BagPile> Piles(Inventory inventory)
    {
        foreach (string id in _piles.Select(p => p.ItemId).Concat(inventory.Items.Keys).Distinct().ToList())
        {
            int gap = inventory.Count(id) - _piles.Where(p => p.ItemId == id).Sum(p => p.Count);
            if (gap > 0)
            {
                int first = _piles.FindIndex(p => p.ItemId == id);
                if (first < 0)
                {
                    _piles.Add(new BagPile(id, gap));
                }
                else
                {
                    _piles[first] = _piles[first] with { Count = _piles[first].Count + gap };
                }
            }

            while (gap < 0)
            {
                int last = _piles.FindLastIndex(p => p.ItemId == id);
                int taken = Math.Min(_piles[last].Count, -gap);
                Shrink(last, taken);
                gap += taken;
            }
        }

        return _piles;
    }

    /// <summary>Pour la sauvegarde.</summary>
    public List<BagPile> Capture(Inventory inventory) => Piles(inventory).ToList();

    /// <summary>
    /// Annonce que des objets vont quitter CETTE pile (vendus, jetés) : sans cela, ils partiraient de la
    /// dernière. À appeler juste avant de les retirer du sac.
    /// </summary>
    public void TakeFrom(int index, int count)
    {
        if (Has(index) && count > 0)
        {
            Shrink(index, Math.Min(count, _piles[index].Count));
        }
    }

    /// <summary>Coupe une pile : <paramref name="count"/> exemplaires vont dans une nouvelle, juste après.</summary>
    public bool Split(int index, int count)
    {
        if (!Has(index) || count <= 0 || count >= _piles[index].Count)
        {
            return false;
        }

        _piles[index] = _piles[index] with { Count = _piles[index].Count - count };
        _piles.Insert(index + 1, new BagPile(_piles[index].ItemId, count));
        return true;
    }

    /// <summary>Dépose une pile sur une autre : elles se réunissent si c'est le même objet, sinon échangent leur place.</summary>
    /// <param name="from">Pile prise.</param>
    /// <param name="onto">Pile visée ; au-delà de la dernière : la pile va au bout.</param>
    /// <returns>Vrai si les deux piles n'en font plus qu'une.</returns>
    public bool Drop(int from, int onto)
    {
        if (!Has(from) || from == onto || onto < 0)
        {
            return false;
        }

        BagPile moved = _piles[from];
        if (onto >= _piles.Count)
        {
            _piles.RemoveAt(from);
            _piles.Add(moved);
            return false;
        }

        if (_piles[onto].ItemId == moved.ItemId)
        {
            _piles[onto] = moved with { Count = moved.Count + _piles[onto].Count };
            _piles.RemoveAt(from);
            return true;
        }

        (_piles[from], _piles[onto]) = (_piles[onto], moved);
        return false;
    }

    /// <summary>Réunit les piles d'un même objet, à la place de la première. Sans objet précisé : toutes.</summary>
    /// <returns>Combien de piles ont disparu dans une autre.</returns>
    public int Stack(string? itemId = null)
    {
        int before = _piles.Count;
        for (int i = 0; i < _piles.Count; i++)
        {
            BagPile pile = _piles[i];
            if (itemId is not null && pile.ItemId != itemId)
            {
                continue;
            }

            _piles[i] = pile with { Count = _piles.Where(p => p.ItemId == pile.ItemId).Sum(p => p.Count) };
            for (int j = _piles.Count - 1; j > i; j--)
            {
                if (_piles[j].ItemId == pile.ItemId)
                {
                    _piles.RemoveAt(j);
                }
            }
        }

        return before - _piles.Count;
    }

    /// <summary>Range : par nature d'abord, par nom ensuite, la plus grosse pile devant. Les piles coupées le restent.</summary>
    public void Sort(Func<string, int> kind, Func<string, string> name)
    {
        List<BagPile> sorted = _piles.OrderBy(p => kind(p.ItemId)).ThenBy(p => name(p.ItemId), StringComparer.CurrentCultureIgnoreCase).ThenBy(p => p.ItemId, StringComparer.Ordinal).ThenByDescending(p => p.Count).ToList();
        _piles.Clear();
        _piles.AddRange(sorted);
    }

    private bool Has(int index) => index >= 0 && index < _piles.Count;

    private void Shrink(int index, int count)
    {
        if (_piles[index].Count <= count)
        {
            _piles.RemoveAt(index);
        }
        else
        {
            _piles[index] = _piles[index] with { Count = _piles[index].Count - count };
        }
    }
}
