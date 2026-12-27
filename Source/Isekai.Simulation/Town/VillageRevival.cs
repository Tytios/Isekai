using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;

namespace Isekai.Simulation.Town;

/// <summary>Où en est un village mort que le héros relève, lieu après lieu.</summary>
public enum VillageLife
{
    /// <summary>Presque plus personne : les volets battent.</summary>
    Silent,

    /// <summary>Quelques feux : un lieu a repris vie.</summary>
    Embers,

    Hamlet,

    Village,

    /// <summary>Tout est relevé, et le bourg a sa guilde.</summary>
    Town,
}

/// <summary>
/// Un village mort revit par des quêtes : chaque lieu en ruine demande des matériaux, une chasse, ou les deux. Ce qui
/// est rebâti le reste : rien ne se dégrade quand le héros est ailleurs (demande de l'auteur du 27/12/2026).
/// </summary>
/// <remarks>Les comptes sont ceux des chantiers (<see cref="VillageWorks"/>) ; ici, ce qu'on en déduit.</remarks>
public static class VillageRevival
{
    /// <summary>Dalles entre le village et la bête qu'il faut chasser : assez près pour y retourner, assez loin pour respirer.</summary>
    public const int NearestLair = 5;

    public const int FarthestLair = 9;

    /// <summary>L'étape de vie : un premier feu dès le premier lieu, puis un tiers, deux tiers, et tout.</summary>
    public static VillageLife LifeOf(int done, int total)
        => done <= 0 || total <= 0 ? VillageLife.Silent
            : done >= total ? VillageLife.Town
            : done * 3 >= total * 2 ? VillageLife.Village
            : done * 3 >= total ? VillageLife.Hamlet
            : VillageLife.Embers;

    public static VillageLife LifeOf(VillageWorks works, int day) => LifeOf(works.DoneCount(day), works.Plans.Count);

    /// <summary>
    /// Où vit chaque espèce à chasser : une chasse demandée a toujours sa proie dans les environs. Toujours au même
    /// endroit pour une graine de monde.
    /// </summary>
    /// <param name="village">Dalle centrale du village.</param>
    /// <param name="preys">Espèces, dans l'ordre des lieux.</param>
    /// <param name="isFree">La dalle peut-elle porter un repaire ?</param>
    /// <param name="seed">Graine du monde.</param>
    public static IReadOnlyDictionary<string, HexCoord> LairsAround(HexCoord village, IEnumerable<string> preys, Func<HexCoord, bool> isFree, int seed)
    {
        var lairs = new Dictionary<string, HexCoord>();
        List<HexCoord> spots = HexCoord.Range(village, FarthestLair).Where(c => c.DistanceTo(village) >= NearestLair && isFree(c)).OrderBy(c => c.Q).ThenBy(c => c.R).ToList();
        SeededRandom random = Draw.For(seed, "prey-lair", village.Q, village.R);
        foreach (string prey in preys.Distinct())
        {
            List<HexCoord> open = spots.Where(c => lairs.Values.All(l => l.DistanceTo(c) >= 4)).ToList();
            if (open.Count == 0)
            {
                open = spots.Except(lairs.Values).ToList();
            }

            if (open.Count == 0)
            {
                break;
            }

            lairs[prey] = open[random.Next(0, open.Count)];
        }

        return lairs;
    }
}
