using System;
using System.Collections.Generic;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;

namespace Isekai.Simulation.World;

/// <summary>
/// Comportement des monstres en exploration : flâner près de leur repaire, défendre leur territoire,
/// craindre un héros bien plus fort (notes de conception §7.9 et §9). La détection est dans
/// <see cref="Stalking"/>.
/// </summary>
public static class ExplorationAi
{
    /// <summary>
    /// Un monstre territorial (§9 : gros monstre solitaire) défend-il son domaine ? Oui si le héros
    /// y est entré (distance au repaire au plus <paramref name="territoryRadius"/>).
    /// </summary>
    public static bool Defends(HexCoord home, HexCoord hero, int territoryRadius)
        => territoryRadius > 0 && home.DistanceTo(hero) <= territoryRadius;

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
    /// <param name="map">Le monde.</param>
    /// <param name="current">Où il est.</param>
    /// <param name="home">Son repaire.</param>
    /// <param name="leash">Jusqu'où il s'en éloigne.</param>
    /// <param name="random">Tirage.</param>
    /// <param name="occupied">Cases prises.</param>
    /// <param name="shuns">Cases qu'il évite (les abords d'un chemin). Pris au milieu, il en sort par où il peut.</param>
    public static HexCoord? PickWanderStep(HexMap map, HexCoord current, HexCoord home, int leash, IRandom random, ISet<HexCoord> occupied, Func<HexCoord, bool>? shuns = null)
    {
        var options = new List<HexCoord>();
        foreach (HexCoord next in current.Neighbors())
        {
            if (map.IsWalkable(next) && !occupied.Contains(next) && next.DistanceTo(home) <= leash)
            {
                options.Add(next);
            }
        }

        if (shuns is not null && (options.Exists(o => !shuns(o)) || !shuns(current)))
        {
            options.RemoveAll(o => shuns(o));
        }

        return options.Count == 0 ? null : options[random.Next(0, options.Count)];
    }
}
