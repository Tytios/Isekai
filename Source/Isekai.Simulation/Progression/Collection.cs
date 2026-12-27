using System;
using System.Collections.Generic;
using System.Linq;

namespace Isekai.Simulation.Progression;

/// <summary>Une page à remplir : des poissons, des plantes ou des bêtes.</summary>
public sealed record CollectionPage(string Id, IReadOnlyList<string> Entries);

/// <summary>Ce que la collection retient en plus du bestiaire et du carnet de pêche.</summary>
public sealed record CollectionSave
{
    /// <summary>Combien on en a cueilli ou ramassé, par objet.</summary>
    public Dictionary<string, int> Found { get; init; } = new();

    /// <summary>Pages déjà montrées et récompensées.</summary>
    public List<string> Rewarded { get; init; } = new();
}

/// <summary>Le carnet de collection (§11.17) : des pages, ce qui y manque, et ce qu'on peut aller montrer.</summary>
public static class Collection
{
    public static int CountOn(CollectionPage page, Func<string, bool> has) => page.Entries.Count(has);

    /// <summary>Une page vide n'est pas une page pleine.</summary>
    public static bool IsFull(CollectionPage page, Func<string, bool> has) => page.Entries.Count > 0 && page.Entries.All(has);

    /// <summary>Pages pleines que personne n'a encore vues.</summary>
    public static IEnumerable<CollectionPage> ToShow(IEnumerable<CollectionPage> pages, CollectionSave save, Func<string, bool> has)
        => pages.Where(p => !save.Rewarded.Contains(p.Id) && IsFull(p, has));

    public static CollectionSave Find(CollectionSave save, string item, int count)
        => count <= 0 ? save : save with { Found = new Dictionary<string, int>(save.Found) { [item] = save.Found.GetValueOrDefault(item) + count } };

    public static CollectionSave Reward(CollectionSave save, string page)
        => save.Rewarded.Contains(page) ? save : save with { Rewarded = save.Rewarded.Append(page).ToList() };
}
