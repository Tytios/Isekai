using System;
using System.Collections.Generic;
using System.Linq;

namespace Isekai.Simulation.Progression;

/// <summary>
/// Le coffre du héros, à la maison : ce qu'il ne veut ni porter ni vendre. Il ne pèse rien, n'a pas de limite, et
/// suit le personnage d'un monde à l'autre comme le reste de ses affaires.
/// </summary>
public sealed class Stash
{
    private readonly SortedSet<string> _weapons;

    public Stash(IEnumerable<KeyValuePair<string, int>>? items = null, IEnumerable<BagPile>? piles = null, IEnumerable<string>? weapons = null)
    {
        Items = new Inventory(items);
        Layout = new BagLayout(piles);
        _weapons = new SortedSet<string>(weapons ?? Enumerable.Empty<string>(), StringComparer.Ordinal);
    }

    public Inventory Items { get; }

    public BagLayout Layout { get; }

    public IReadOnlyCollection<string> Weapons => _weapons;

    public bool IsEmpty => Items.Items.Count == 0 && _weapons.Count == 0;

    /// <summary>Du sac au coffre.</summary>
    /// <param name="bag">Le sac.</param>
    /// <param name="layout">Son rangement.</param>
    /// <param name="pile">Pile dont on prend.</param>
    /// <param name="count">Combien, au plus.</param>
    /// <returns>Ce qui a vraiment changé de place.</returns>
    public int Store(Inventory bag, BagLayout layout, int pile, int count) => Move(bag, layout, Items, Layout, pile, count);

    /// <summary>Du coffre au sac.</summary>
    /// <param name="bag">Le sac.</param>
    /// <param name="layout">Son rangement.</param>
    /// <param name="pile">Pile dont on prend.</param>
    /// <param name="count">Combien, au plus.</param>
    /// <returns>Ce qui a vraiment changé de place.</returns>
    public int Take(Inventory bag, BagLayout layout, int pile, int count) => Move(Items, Layout, bag, layout, pile, count);

    /// <summary>Range une arme. Celle qu'on a en main reste en main.</summary>
    public bool StoreWeapon(Loadout loadout, string weaponId)
    {
        if (!loadout.Owned.Contains(weaponId) || loadout.MainHand?.Id == weaponId || loadout.OffHand?.Id == weaponId)
        {
            return false;
        }

        loadout.Remove(weaponId);
        _weapons.Add(weaponId);
        return true;
    }

    /// <summary>Reprend une arme ; une arme déjà possédée entre-temps reste au coffre.</summary>
    public bool TakeWeapon(Loadout loadout, string weaponId)
        => _weapons.Contains(weaponId) && loadout.Acquire(weaponId) && _weapons.Remove(weaponId);

    private static int Move(Inventory from, BagLayout fromLayout, Inventory to, BagLayout toLayout, int pile, int count)
    {
        if (fromLayout.Piles(from).ElementAtOrDefault(pile) is not { } taken || count <= 0)
        {
            return 0;
        }

        int moved = Math.Min(count, taken.Count);
        if (!from.TryRemove(taken.ItemId, moved))
        {
            return 0;
        }

        fromLayout.TakeFrom(pile, moved);
        to.Add(taken.ItemId, moved);
        toLayout.Piles(to);
        return moved;
    }
}
