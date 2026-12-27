using System;
using System.Collections.Generic;
using System.Linq;

namespace Isekai.Simulation.Town;

/// <summary>Un tronçon de route entre deux arrêts.</summary>
/// <param name="From">Un village.</param>
/// <param name="To">L'autre.</param>
/// <param name="Meters">Sa longueur.</param>
public sealed record CoachRoad(int From, int To, double Meters);

/// <summary>Ce que coûte un voyage.</summary>
/// <param name="Meters">Chemin parcouru.</param>
/// <param name="Hours">Heures passées sur le banc.</param>
/// <param name="Price">Prix de la place, en cuivre.</param>
public sealed record CoachTrip(double Meters, double Hours, int Price);

/// <summary>
/// La carriole des voyageurs (notes de conception §11.15) : de village en village, pour quelques pièces. C'est la récompense
/// de les avoir relevés : on ne refait plus à pied une route qu'on connaît déjà.
/// </summary>
/// <remarks>Rien n'attaque en chemin : les dangers de la route sont pour les escortes, qu'on choisit.</remarks>
public static class Coach
{
    /// <summary>Le prix de base, puis tant de mètres par pièce.</summary>
    public const int BasePrice = 4;

    public const double MetersPerCoin = 45;

    /// <summary>Mètres par heure du monde : plus vite qu'à pied, jamais instantané.</summary>
    public const double MetersPerHour = 190;

    /// <summary>Un village relevé reçoit la carriole dès qu'on s'y dit bonjour d'une porte à l'autre.</summary>
    public const VillageLife StopsFrom = VillageLife.Hamlet;

    /// <summary>Les colporteurs suivent, une fois qu'il y a de quoi remplir un étal.</summary>
    public const VillageLife TradesFrom = VillageLife.Village;

    public static CoachTrip Trip(double meters)
        => new(meters, Math.Round(Math.Max(0.5, meters / MetersPerHour), 1), BasePrice + (int)Math.Ceiling(Math.Max(0, meters) / MetersPerCoin));

    /// <summary>Longueur du plus court chemin par les routes ouvertes (<c>null</c> : aucune n'y mène).</summary>
    public static double? Distance(IReadOnlyCollection<CoachRoad> roads, int from, int to)
    {
        var best = new Dictionary<int, double> { [from] = 0 };
        var done = new HashSet<int>();
        while (best.Where(b => !done.Contains(b.Key)).OrderBy(b => b.Value).ThenBy(b => b.Key).Select(b => (int?)b.Key).FirstOrDefault() is { } here)
        {
            if (here == to)
            {
                return best[here];
            }

            done.Add(here);
            foreach (CoachRoad road in roads.Where(r => r.From == here || r.To == here))
            {
                int next = road.From == here ? road.To : road.From;
                double length = best[here] + road.Meters;
                if (!best.TryGetValue(next, out double known) || length < known)
                {
                    best[next] = length;
                }
            }
        }

        return null;
    }
}
