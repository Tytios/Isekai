using System;
using System.Collections.Generic;
using System.Linq;

namespace Isekai.Simulation.World;

/// <summary>Quelqu'un qui a échappé au héros, ou qui l'a laissé pour mort.</summary>
/// <param name="Id">Identifiant (« evade-3 »).</param>
/// <param name="Species">Son espèce.</param>
/// <param name="Name">Son nom, surnom compris.</param>
/// <param name="Mark">À quoi on le reconnaît (« avec une jambe qui traîne »).</param>
/// <param name="Levels">Niveaux au-dessus de ceux de son espèce.</param>
/// <param name="BackOn">Jour où il ose revenir.</param>
/// <param name="Q">Dalle où on peut le recroiser.</param>
/// <param name="R">Dalle où on peut le recroiser.</param>
/// <param name="WonOnce">Il a déjà mis le héros à terre.</param>
/// <param name="WeaponId">L'arme prise au héros, qu'il porte.</param>
public sealed record Fugitive(string Id, string Species, string Name, string Mark, int Levels, int BackOn, int Q, int R, bool WonOnce, string? WeaponId = null);

/// <summary>
/// Les ennemis qui reviennent (demande de l'auteur du 26/12/2026) : un bandit ou un gobelin échappé reçoit un nom et une
/// marque ; on en parle à la taverne, et on le recroise au même endroit, un peu plus fort.
/// </summary>
/// <remarks>
/// Volontairement simple, comme <see cref="Veterans"/> : une courte liste de gens, sans hiérarchie entre eux, sans luttes
/// de pouvoir ni promotions, sans souvenirs dialogués des rencontres (brevet « Nemesis » de Warner Bros).
/// </remarks>
public sealed class Fugitives
{
    /// <summary>Jamais plus à la fois : au-delà, on ne retient plus les noms.</summary>
    public const int Most = 2;

    /// <summary>Jours d'absence avant de recroiser quelqu'un.</summary>
    public const int DaysAway = 2;

    /// <summary>Plafond des niveaux gagnés.</summary>
    public const int MaxLevels = 4;

    private readonly List<Fugitive> _all;
    private int _count;

    public Fugitives(IEnumerable<Fugitive>? all = null, int count = 0)
    {
        _all = all?.ToList() ?? new List<Fugitive>();
        _count = Math.Max(count, _all.Count);
    }

    public IReadOnlyList<Fugitive> All => _all;

    /// <summary>Combien il y en a eu depuis le début (sert aux noms, et à la sauvegarde).</summary>
    public int Count => _count;

    public bool HasRoom => _all.Count < Most;

    public Fugitive? Find(string id) => _all.FirstOrDefault(f => f.Id == id);

    /// <summary>Un inconnu devient quelqu'un ; <c>null</c> s'ils sont déjà assez nombreux.</summary>
    /// <param name="species">Son espèce.</param>
    /// <param name="names">Noms possibles pour son peuple, pris à tour de rôle.</param>
    /// <param name="marks">Surnom et marque, ensemble (« le Boiteux|avec une jambe qui traîne »).</param>
    /// <param name="day">Jour de la rencontre.</param>
    /// <param name="cell">Où elle a eu lieu.</param>
    /// <param name="won">Il a mis le héros à terre.</param>
    /// <param name="weapon">Ce qu'il lui a pris.</param>
    public Fugitive? Remember(string species, IReadOnlyList<string> names, IReadOnlyList<string> marks, int day, Hex.HexCoord cell, bool won, string? weapon = null)
    {
        if (!HasRoom || names.Count == 0 || marks.Count == 0)
        {
            return null;
        }

        string[] mark = marks[_count * 3 % marks.Count].Split('|');
        // Deux noms ou deux surnoms identiques côte à côte : on ne saurait plus de qui l'on parle.
        string first = Enumerable.Range(_count, names.Count).Select(i => names[i % names.Count]).FirstOrDefault(n => _all.All(f => !f.Name.StartsWith(n, StringComparison.Ordinal))) ?? names[_count % names.Count];
        var fugitive = new Fugitive($"evade-{_count++}", species, $"{first} {mark[0]}", mark[^1], won ? 2 : 1, day + DaysAway, cell.Q, cell.R, won, weapon);
        _all.Add(fugitive);
        return fugitive;
    }

    /// <summary>Il s'en est encore tiré : il reviendra, un peu plus sûr de lui.</summary>
    public Fugitive? Again(string id, int day, bool won, string? weapon = null)
    {
        int at = _all.FindIndex(f => f.Id == id);
        if (at < 0)
        {
            return null;
        }

        Fugitive old = _all[at];
        return _all[at] = old with { Levels = Math.Min(MaxLevels, old.Levels + (won ? 2 : 1)), BackOn = day + DaysAway, WonOnce = old.WonOnce || won, WeaponId = old.WeaponId ?? weapon };
    }

    /// <summary>Il ne reviendra plus.</summary>
    public bool Forget(string id) => _all.RemoveAll(f => f.Id == id) > 0;

    /// <summary>Ceux qu'on peut recroiser aujourd'hui.</summary>
    public IEnumerable<Fugitive> Back(int day) => _all.Where(f => day >= f.BackOn);
}
