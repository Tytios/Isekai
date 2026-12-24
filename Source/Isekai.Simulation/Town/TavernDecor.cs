using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Common;

namespace Isekai.Simulation.Town;

/// <summary>Famille d'un objet de décor.</summary>
public enum DecorTheme
{
    /// <summary>Têtes de bêtes, cornes : la fierté des chasseurs.</summary>
    Trophy,
    Picture,

    /// <summary>Tonneaux, sacs, bûches : ce qui sert.</summary>
    Stock,

    /// <summary>Outils, casseroles, filets, tentures…</summary>
    Craft,
}

/// <summary>Un emplacement contre un mur.</summary>
/// <param name="Id">Nom du repère.</param>
/// <param name="OnFloor">Posé au sol (sinon accroché).</param>
/// <param name="Width">Largeur libre, en mètres.</param>
public sealed record DecorSlot(string Id, bool OnFloor, double Width);

/// <summary>Un objet que les tavernes peuvent avoir.</summary>
/// <param name="Id">Nom de l'objet.</param>
/// <param name="Theme">Famille.</param>
/// <param name="OnFloor">Se pose au sol (sinon s'accroche).</param>
/// <param name="Width">Largeur, en mètres.</param>
/// <param name="Max">Combien au plus dans une même salle.</param>
public sealed record DecorItem(string Id, DecorTheme Theme, bool OnFloor, double Width, int Max = 1);

/// <summary>
/// Le décor d'une taverne, tiré au sort d'après sa graine : deux salles ne se ressemblent pas, mais on
/// retrouve la sienne à chaque visite.
/// </summary>
public static class TavernDecor
{
    /// <summary>Ce qu'aucune taverne n'oublie, dans l'ordre où l'on accroche.</summary>
    private static readonly DecorTheme[] Musts = { DecorTheme.Trophy, DecorTheme.Stock, DecorTheme.Picture, DecorTheme.Trophy };

    /// <param name="slots">Emplacements de la salle.</param>
    /// <param name="items">Objets possibles.</param>
    /// <param name="seed">Graine de la taverne.</param>
    /// <param name="fill">Part des emplacements garnis (0 à 1).</param>
    /// <returns>Emplacement → objet.</returns>
    public static IReadOnlyDictionary<string, string> Pick(IReadOnlyList<DecorSlot> slots, IReadOnlyList<DecorItem> items, int seed, double fill = 0.97)
    {
        var random = new SeededRandom(seed);
        var picked = new Dictionary<string, string>();
        var free = slots.ToList();
        random.Shuffle(free);

        List<DecorItem> Fitting(DecorSlot slot, DecorTheme? theme) => items
            .Where(i => i.OnFloor == slot.OnFloor && i.Width <= slot.Width && (theme is null || i.Theme == theme) && picked.Values.Count(v => v == i.Id) < i.Max)
            .ToList();

        void Hang(DecorSlot slot, List<DecorItem> fitting)
        {
            // Ce qui n'est pas encore dans la salle passe d'abord.
            List<DecorItem> fresh = fitting.Where(i => !picked.ContainsValue(i.Id)).ToList();
            List<DecorItem> from = fresh.Count > 0 ? fresh : fitting;
            picked[slot.Id] = from[random.Next(0, from.Count)].Id;
            free.Remove(slot);
        }

        foreach (DecorTheme theme in Musts)
        {
            if (free.FirstOrDefault(s => Fitting(s, theme).Count > 0) is { } slot)
            {
                Hang(slot, Fitting(slot, theme));
            }
        }

        foreach (DecorSlot slot in free.ToList())
        {
            if (random.Next(0, 100) < fill * 100 && Fitting(slot, null) is { Count: > 0 } fitting)
            {
                Hang(slot, fitting);
            }
        }

        return picked;
    }
}
