using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Common;
using Isekai.Simulation.Progression;

namespace Isekai.Simulation.Town;

/// <summary>Une grosse bête tuée, qui attend qu'on la débite (sauvegardée telle quelle).</summary>
/// <param name="Species">Espèce.</param>
/// <param name="Q">Dalle où elle est tombée.</param>
/// <param name="R">Dalle où elle est tombée.</param>
/// <param name="Quarters">Quartiers encore sur place.</param>
/// <param name="At">Temps de jeu de sa mort : au bout d'un jour, il n'en reste rien.</param>
public sealed record Carcass(string Species, int Q, int R, int Quarters, double At);

/// <summary>
/// Le dépeçage (demande de l'auteur du 24/12/2026). Sur place, on débite grossièrement : des quartiers
/// lourds, qu'il faut rapporter. Le dépeceur de la guilde les démantèle finement contre une commission ; un bon boucher
/// finit par s'en passer. Les plus grosses bêtes, elles, ne se débitent que dans sa salle : on les marque, la guilde les ramène.
/// </summary>
/// <remarks>
/// Le choix est dans le poids : tout porter en se traînant, faire deux voyages, ou en laisser. C'est aussi
/// pour cela qu'on achète une monture.
/// </remarks>
public static class Butchery
{
    /// <summary>Poids visé pour un quartier, en kilos.</summary>
    public const double QuarterKilos = 15;

    public const int MaxQuarters = 6;

    /// <summary>Niveau de boucher à partir duquel on démantèle seul, avec des pertes.</summary>
    public const int AloneLevel = 3;

    /// <summary>Au-delà de ce poids, il faut le dépeceur de la guilde et sa table : aucun héros ne la débite, même bon boucher.</summary>
    public const double KnackerKilos = 100;

    public static bool NeedsKnacker(double kilos) => kilos > KnackerKilos;

    /// <summary>Ce que garde la guilde.</summary>
    public const double Commission = 0.2;

    /// <summary>Un quartier rend un peu plus que ce qu'on ramasse à la hâte après un combat.</summary>
    private const double Richness = 1.3;

    private const string Prefix = "carcass_";

    public static string QuarterOf(string species) => Prefix + species;

    /// <summary>Espèce d'un quartier (<c>null</c> : cet objet n'en est pas un).</summary>
    public static string? SpeciesOf(string itemId) => itemId.StartsWith(Prefix, StringComparison.Ordinal) ? itemId[Prefix.Length..] : null;

    public static int Quarters(double kilos) => kilos <= 0 ? 0 : Math.Clamp((int)Math.Round(kilos / QuarterKilos), 1, MaxQuarters);

    public static double QuarterWeight(double kilos) => kilos <= 0 ? 0 : Math.Round(kilos / Quarters(kilos), 1);

    /// <summary>Part récupérée quand on démantèle soi-même (0 : on ne sait pas encore).</summary>
    public static double YieldAlone(int level) => level < AloneLevel ? 0 : Math.Min(1, 0.6 + (0.15 * (level - AloneLevel)));

    /// <summary>Démantèle des quartiers, et renvoie ce qu'on en tire.</summary>
    /// <param name="table">Butin de l'espèce.</param>
    /// <param name="quarters">Nombre de quartiers.</param>
    /// <param name="yield">Part récupérée (1 : rien de perdu).</param>
    /// <param name="random">Tirages.</param>
    public static SortedDictionary<string, int> Dismantle(IEnumerable<LootDrop> table, int quarters, double yield, IRandom random)
    {
        var parts = new SortedDictionary<string, int>(StringComparer.Ordinal);
        List<LootDrop> drops = table.ToList();
        for (int i = 0; i < quarters; i++)
        {
            foreach (LootDrop drop in drops)
            {
                // Au-dessus de 100 %, le surplus est une chance d'un morceau de plus.
                int chance = (int)Math.Round(drop.Chance * Richness * yield * 1000);
                int count = (chance / 1000) + (random.Next(0, 1000) < chance % 1000 ? 1 : 0);
                if (count > 0)
                {
                    parts[drop.ItemId] = parts.GetValueOrDefault(drop.ItemId) + count;
                }
            }
        }

        return parts;
    }

    /// <summary>Partage : la guilde prélève sa part, tirée au sort parmi les morceaux.</summary>
    /// <returns>Ce qu'elle garde ; <paramref name="parts"/> n'a plus que ce qui revient au héros.</returns>
    public static SortedDictionary<string, int> TakeShare(IDictionary<string, int> parts, IRandom random)
    {
        var share = new SortedDictionary<string, int>(StringComparer.Ordinal);
        List<string> pieces = parts.OrderBy(p => p.Key, StringComparer.Ordinal).SelectMany(p => Enumerable.Repeat(p.Key, p.Value)).ToList();
        for (int left = (int)Math.Ceiling(pieces.Count * Commission); left > 0 && pieces.Count > 1; left--)
        {
            int index = random.Next(0, pieces.Count);
            string id = pieces[index];
            pieces.RemoveAt(index);
            share[id] = share.GetValueOrDefault(id) + 1;
            if (--parts[id] == 0)
            {
                parts.Remove(id);
            }
        }

        return share;
    }

    /// <summary>Vente directe à la guilde : le prix, moins sa commission.</summary>
    public static int AfterCommission(int value) => (int)Math.Floor(value * (1 - Commission));
}
