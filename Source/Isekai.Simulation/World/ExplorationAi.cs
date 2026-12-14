using System.Collections.Generic;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;

namespace Isekai.Simulation.World;

/// <summary>
/// Comportement des monstres en exploration (temps réel) : flâner près de leur repaire,
/// repérer le héros, l'éviter s'il est bien plus fort (notes de conception §7.9 et §9).
/// </summary>
public static class ExplorationAi
{
    /// <summary>
    /// Le monstre repère-t-il le héros ? Il faut être à portée de perception et le voir
    /// (les bosquets cachent le héros : la discrétion compte).
    /// </summary>
    public static bool Perceives(HexMap map, HexCoord monster, HexCoord hero, int perceptionRange)
        => monster.DistanceTo(hero) <= perceptionRange && HexPathfinder.HasLineOfSight(map, monster, hero);

    /// <summary>Portée de perception gagnée par un monstre en alerte (le héros vient de le fuir, §8.2).</summary>
    public const int AlertPerceptionBonus = 2;

    /// <summary>Distance maximale (en dalles) à laquelle un monstre en alerte poursuit le héros.</summary>
    public const int PursuitRange = 7;

    /// <summary>Portée de perception, augmentée quand le monstre est en alerte.</summary>
    public static int PerceptionRange(int baseRange, bool alerted) => baseRange + (alerted ? AlertPerceptionBonus : 0);

    /// <summary>
    /// Un monstre territorial (§9 : gros monstre solitaire) défend-il son domaine ? Oui si le héros
    /// y est entré (distance au repaire au plus <paramref name="territoryRadius"/>).
    /// </summary>
    public static bool Defends(HexCoord home, HexCoord hero, int territoryRadius)
        => territoryRadius > 0 && home.DistanceTo(hero) <= territoryRadius;

    /// <summary>
    /// Un monstre en alerte poursuit-il le héros (§8.2, §9) ? Oui s'il n'est pas trop loin :
    /// il le traque même sans le voir, à la trace, mais abandonne au-delà de <see cref="PursuitRange"/>.
    /// </summary>
    public static bool Pursues(HexCoord monster, HexCoord hero, bool alerted)
        => alerted && monster != hero && monster.DistanceTo(hero) <= PursuitRange;

    /// <summary>
    /// Vrai si l'écart de niveau est tel que le monstre évite le combat au lieu de l'engager
    /// (un slime niveau 1 fuit un héros niveau 10).
    /// </summary>
    public static bool Avoids(int monsterLevel, int heroLevel, int avoidLevelGap)
        => heroLevel - monsterLevel >= avoidLevelGap;

    /// <summary>
    /// Prochaine case d'un monstre qui flâne : une voisine praticable qui ne l'éloigne pas
    /// trop de son repaire, ou <c>null</c> s'il reste sur place.
    /// </summary>
    public static HexCoord? PickWanderStep(HexMap map, HexCoord current, HexCoord home, int leash, IRandom random, ISet<HexCoord> occupied)
    {
        var options = new List<HexCoord>();
        foreach (HexCoord next in current.Neighbors())
        {
            if (map.IsWalkable(next) && !occupied.Contains(next) && next.DistanceTo(home) <= leash)
            {
                options.Add(next);
            }
        }

        return options.Count == 0 ? null : options[random.Next(0, options.Count)];
    }

    /// <summary>
    /// Prochaine case d'un monstre qui évite le héros : la voisine praticable la plus éloignée
    /// de lui, si elle l'éloigne vraiment.
    /// </summary>
    public static HexCoord? PickAvoidStep(HexMap map, HexCoord current, HexCoord hero, ISet<HexCoord> occupied)
    {
        HexCoord? best = null;
        int bestDistance = current.DistanceTo(hero);
        foreach (HexCoord next in current.Neighbors())
        {
            int distance = next.DistanceTo(hero);
            if (distance > bestDistance && map.IsWalkable(next) && !occupied.Contains(next))
            {
                best = next;
                bestDistance = distance;
            }
        }

        return best;
    }
}
