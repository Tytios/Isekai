using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Common;

namespace Isekai.Simulation.Progression;

/// <summary>Partage du butin d'un combat gagné à plusieurs (règle de l'auteur du 25/12/2026) : le hasard décide.</summary>
public static class LootSplit
{
    /// <summary>Tire chaque objet, un par un, entre tous les participants, à chances égales.</summary>
    /// <returns>La part de chacun, dans l'ordre des participants.</returns>
    public static IReadOnlyList<SortedDictionary<string, int>> Among(IReadOnlyDictionary<string, int> loot, int participants, IRandom random)
    {
        List<SortedDictionary<string, int>> shares = Enumerable.Range(0, Math.Max(1, participants)).Select(_ => new SortedDictionary<string, int>(StringComparer.Ordinal)).ToList();
        // Trié : le même tirage donne le même partage sur toutes les machines.
        foreach ((string id, int count) in loot.OrderBy(l => l.Key, StringComparer.Ordinal))
        {
            for (int i = 0; i < count; i++)
            {
                SortedDictionary<string, int> share = shares[random.Next(0, shares.Count)];
                share[id] = share.GetValueOrDefault(id) + 1;
            }
        }

        return shares;
    }

    /// <summary>Partage des pièces, à parts égales ; celles qui restent vont aux premiers.</summary>
    public static IReadOnlyList<int> Coins(int copper, int participants)
    {
        int count = Math.Max(1, participants), total = Math.Max(0, copper);
        return Enumerable.Range(0, count).Select(i => (total / count) + (i < total % count ? 1 : 0)).ToList();
    }
}
