using System;
using System.Collections.Generic;
using System.Linq;

namespace Isekai.Simulation.Progression;

/// <summary>Une prise dont on se souvient.</summary>
/// <param name="Id">Espèce, ou donjon.</param>
/// <param name="Name">Ce qui est gravé dessous (« Loup croc-de-fer le Borgne »).</param>
/// <param name="Level">Niveau de la bête, ou du donjon.</param>
/// <param name="Day">Jour de la prise.</param>
public sealed record Trophy(string Id, string Name, int Level, int Day);

/// <summary>Trophées à sauvegarder. Absents des anciennes parties : murs nus.</summary>
public sealed record TrophySave(IReadOnlyList<Trophy>? Heads = null, IReadOnlyList<Trophy>? Mementos = null);

/// <summary>
/// Ce que le héros rapporte chez ses parents (notes de conception §10.12) : une tête par espèce, celle de la plus
/// belle bête, et un souvenir par donjon. Il appartient au personnage, pas au monde.
/// </summary>
public sealed class TrophyRoom
{
    private readonly Dictionary<string, Trophy> _heads;
    private readonly Dictionary<string, Trophy> _mementos;

    public TrophyRoom(TrophySave? save = null)
    {
        _heads = ById(save?.Heads);
        _mementos = ById(save?.Mementos);
    }

    /// <summary>Têtes, de la plus redoutable à la moins : les murs n'ont pas de place pour toutes.</summary>
    public IReadOnlyList<Trophy> Heads => _heads.Values.OrderByDescending(t => t.Level).ThenBy(t => t.Day).ThenBy(t => t.Id, StringComparer.Ordinal).ToList();

    public IReadOnlyList<Trophy> Mementos => _mementos.Values.OrderBy(t => t.Day).ThenBy(t => t.Id, StringComparer.Ordinal).ToList();

    /// <summary>Accroche une tête ; une plus belle bête de la même espèce prend sa place.</summary>
    /// <returns>Vrai s'il y a du nouveau au mur.</returns>
    public bool Hang(Trophy head)
    {
        if (_heads.TryGetValue(head.Id, out Trophy? old) && old.Level >= head.Level)
        {
            return false;
        }

        _heads[head.Id] = head;
        return true;
    }

    /// <summary>Pose le souvenir d'un donjon : le premier compte, on ne le remplace pas.</summary>
    public bool Keep(Trophy memento) => _mementos.TryAdd(memento.Id, memento);

    /// <summary>Le souvenir de ce donjon est à la maison : son maître est tombé au moins une fois.</summary>
    public bool Has(string dungeon) => _mementos.ContainsKey(dungeon);

    public TrophySave Capture() => new(Heads, Mementos);

    private static Dictionary<string, Trophy> ById(IEnumerable<Trophy>? trophies)
        => (trophies ?? Enumerable.Empty<Trophy>()).GroupBy(t => t.Id).ToDictionary(g => g.Key, g => g.First());
}
