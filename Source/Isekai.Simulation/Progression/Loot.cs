using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;

namespace Isekai.Simulation.Progression;

/// <summary>
/// Objet que peut laisser un type de monstre (peau, croc, gelée…) : chance d'en obtenir, puis
/// quantité tirée entre <see cref="Min"/> et <see cref="Max"/> compris.
/// </summary>
public sealed record LootDrop(string MonsterId, string ItemId, float Chance, int Min = 1, int Max = 1);

/// <summary>
/// Le sac du héros : des objets empilés par identifiant (matériaux de butin pour l'instant).
/// </summary>
/// <remarks>
/// Les objets n'ont pas encore d'usage (artisanat, quêtes de la guilde : plus tard, §10) ; le sac
/// les garde et la sauvegarde les conserve. Les quantités sont toujours positives : un objet
/// tombé à zéro disparaît du sac.
/// </remarks>
public sealed class Inventory
{
    private readonly SortedDictionary<string, int> _items = new(StringComparer.Ordinal);

    public Inventory(IEnumerable<KeyValuePair<string, int>>? items = null)
    {
        foreach ((string id, int count) in items ?? Enumerable.Empty<KeyValuePair<string, int>>())
        {
            Add(id, count);
        }
    }

    /// <summary>Contenu du sac, trié par identifiant (ordre stable pour l'affichage et la sauvegarde).</summary>
    public IReadOnlyDictionary<string, int> Items => _items;

    public int Count(string itemId) => _items.TryGetValue(itemId, out int count) ? count : 0;

    /// <summary>Ajoute des objets (une quantité nulle ou négative est ignorée).</summary>
    public void Add(string itemId, int count)
    {
        if (count <= 0 || string.IsNullOrEmpty(itemId))
        {
            return;
        }

        _items[itemId] = Count(itemId) + count;
    }

    /// <summary>Retire des objets si le sac en contient assez ; sinon ne change rien.</summary>
    public bool TryRemove(string itemId, int count)
    {
        int owned = Count(itemId);
        if (count <= 0 || owned < count)
        {
            return false;
        }

        if (owned == count)
        {
            _items.Remove(itemId);
        }
        else
        {
            _items[itemId] = owned - count;
        }

        return true;
    }
}

/// <summary>Tirage du butin à la fin d'un combat.</summary>
/// <remarks>
/// Mêmes règles que <see cref="SkillDrops"/> : un tirage par entrée et par monstre <b>tué</b>
/// (un fuyard n'en laisse pas), rien en cas de défaite.
/// </remarks>
public static class Loot
{
    /// <summary>Tire le butin, l'ajoute au sac et renvoie ce qui a été obtenu (par objet, cumulé).</summary>
    public static IReadOnlyDictionary<string, int> Roll(CombatSession session, Combatant hero, IEnumerable<LootDrop> table, Inventory inventory, IRandom random)
    {
        var gained = new SortedDictionary<string, int>(StringComparer.Ordinal);
        if (session.Outcome == CombatOutcome.Defeat)
        {
            return gained;
        }

        List<LootDrop> drops = table.ToList();
        foreach (Combatant monster in session.Combatants.Where(c => c.Team != hero.Team && !c.IsAlive && !c.FellToOthers))
        {
            RollDrops(drops.Where(d => d.MonsterId == monster.DefinitionId), inventory, random, gained);
        }

        return gained;
    }

    /// <summary>
    /// Tire directement une liste de butin (coffre, ruines…), sans combat : chaque ligne est
    /// tirée une fois. <see cref="LootDrop.MonsterId"/> n'est pas utilisé.
    /// </summary>
    public static IReadOnlyDictionary<string, int> RollTable(IEnumerable<LootDrop> table, Inventory inventory, IRandom random)
    {
        var gained = new SortedDictionary<string, int>(StringComparer.Ordinal);
        RollDrops(table, inventory, random, gained);
        return gained;
    }

    private static void RollDrops(IEnumerable<LootDrop> drops, Inventory inventory, IRandom random, IDictionary<string, int> gained)
    {
        foreach (LootDrop drop in drops)
        {
            // Tirage sur 10 000, comme pour les compétences rares.
            if (random.Next(0, 10_000) >= (int)MathF.Round(Math.Clamp(drop.Chance, 0f, 1f) * 10_000))
            {
                continue;
            }

            int min = Math.Max(1, drop.Min);
            int count = random.Next(min, Math.Max(min, drop.Max) + 1);
            inventory.Add(drop.ItemId, count);
            gained[drop.ItemId] = (gained.TryGetValue(drop.ItemId, out int already) ? already : 0) + count;
        }
    }
}
