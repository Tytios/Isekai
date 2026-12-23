using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Common;
using Isekai.Simulation.Progression;
using Isekai.Simulation.World;

namespace Isekai.Simulation.Town;

/// <summary>Une espèce que les groupes peuvent chasser.</summary>
public sealed record Quarry(string Id, string Name, int Level);

/// <summary>Un groupe cherche quelqu'un : « archer demandé pour un loup alpha ».</summary>
/// <param name="Id">Jour et rang sur le panneau.</param>
/// <param name="Role">Classe cherchée.</param>
/// <param name="QuarryId">Espèce de l'alpha à abattre.</param>
/// <param name="QuarryName">Son nom, pour l'affichage.</param>
/// <param name="Level">Niveau de l'alpha.</param>
/// <param name="Bearing">Direction depuis le hameau, en degrés.</param>
/// <param name="Distance">Distance depuis le hameau, en dalles.</param>
/// <param name="Copper">Part du héros, en cuivre.</param>
/// <param name="Xp">Expérience.</param>
/// <param name="RankPoints">Points de rang.</param>
/// <param name="Companions">Classes des compagnons.</param>
/// <param name="Seed">Graine des noms et du ton de l'annonce.</param>
public sealed record PartyRequest(string Id, AdventurerRole Role, string QuarryId, string QuarryName, int Level, int Bearing, int Distance, int Copper, int Xp, int RankPoints, List<AdventurerRole> Companions, int Seed)
{
    /// <summary>Niveaux qu'un alpha a de plus que les siens.</summary>
    public const int AlphaLevels = 2;
}

/// <summary>Une chasse en groupe acceptée, avec la dalle où l'alpha a été vu.</summary>
public sealed record GroupHunt(PartyRequest Request, int Q, int R);

/// <summary>Le panneau des groupes : de nouvelles demandes chaque matin, les mêmes toute la journée.</summary>
public static class PartyRequests
{
    public const int PerDay = 4;

    /// <summary>Demandes de ce jour. Le tirage ne dépend que du jour, du monde et du rang du héros.</summary>
    /// <param name="day">Jour du monde.</param>
    /// <param name="seed">Graine du monde.</param>
    /// <param name="heroLevel">Les groupes cherchent quelqu'un de leur niveau.</param>
    /// <param name="species">Espèces connues.</param>
    public static IReadOnlyList<PartyRequest> ForDay(int day, int seed, int heroLevel, IReadOnlyList<Quarry> species)
    {
        // Proies à la portée du héros et de deux compagnons ; à défaut, les plus faibles.
        List<Quarry> prey = species.Where(s => s.Level <= heroLevel + 3 && s.Level >= heroLevel - 4).OrderBy(s => s.Level).ThenBy(s => s.Id, StringComparer.Ordinal).ToList();
        if (prey.Count == 0)
        {
            prey = species.OrderBy(s => s.Level).ThenBy(s => s.Id, StringComparer.Ordinal).Take(3).ToList();
        }

        if (prey.Count == 0)
        {
            return Array.Empty<PartyRequest>();
        }

        var random = new SeededRandom(seed ^ (day * 7919));
        List<AdventurerRole> roles = Shuffle(Career.Roles, random);
        var requests = new List<PartyRequest>();
        for (int i = 0; i < PerDay; i++)
        {
            Quarry quarry = prey[random.Next(0, prey.Count)];
            int level = quarry.Level + PartyRequest.AlphaLevels;
            AdventurerRole wanted = roles[i % roles.Count];
            List<AdventurerRole> companions = Shuffle(Career.Roles.Where(r => r != wanted), random).Take(2).ToList();
            requests.Add(new PartyRequest(
                $"{day}:{i}",
                wanted,
                quarry.Id,
                quarry.Name,
                level,
                random.Next(0, 360),
                random.Next(7, 12),
                Math.Max(6, MonsterRanks.Bounty(level) * 3),
                20 + (level * 12),
                8 + (level * 2),
                companions,
                random.Next(0, 100_000)));
        }

        return requests;
    }

    private static List<AdventurerRole> Shuffle(IEnumerable<AdventurerRole> roles, IRandom random)
    {
        var list = roles.ToList();
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = random.Next(0, i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }

        return list;
    }
}
