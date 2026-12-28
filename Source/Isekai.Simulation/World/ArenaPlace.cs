using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;

namespace Isekai.Simulation.World;

/// <summary>Où l'on se bat : l'endroit décide de la taille du terrain et de ses obstacles.</summary>
public enum ArenaPlace
{
    Plain,

    /// <summary>Des arbres serrés, des troncs couchés, et quelque part une clairière.</summary>
    Forest,

    /// <summary>Des éboulis : les rochers viennent par paquets.</summary>
    Rocks,

    /// <summary>Un versant : un côté du terrain domine l'autre.</summary>
    Hill,

    /// <summary>Une rive découpée.</summary>
    Shore,

    /// <summary>Une route dégagée, des caisses tombées sur les bas-côtés.</summary>
    Road,

    /// <summary>Les murs d'une salle dont il ne reste que des morceaux.</summary>
    Ruins,

    /// <summary>Sous terre : court, resserré, des éboulis le long des parois.</summary>
    Cave,

    /// <summary>Une salle bâtie, sous terre : des murs, des angles.</summary>
    Vault,

    /// <summary>Une citerne : un dallage bas que l'eau gagnera, et au milieu un socle qui reste sec.</summary>
    Cistern,

    /// <summary>Une galerie de mine sans lumière : des étais, des braseros froids.</summary>
    Mine,
}

/// <summary>Les cases de départ d'un combat.</summary>
/// <param name="Hero">Le héros.</param>
/// <param name="Monsters">Les monstres ; le premier est celui qui a déclenché le combat.</param>
/// <param name="Allies">Les compagnons du héros.</param>
public sealed record ArenaStarts(HexCoord Hero, IReadOnlyList<HexCoord> Monsters, IReadOnlyList<HexCoord> Allies)
{
    public IEnumerable<HexCoord> All => Monsters.Prepend(Hero).Concat(Allies);
}

/// <summary>Taille du terrain et placement des combattants, selon l'endroit et la façon dont on s'est rencontrés.</summary>
public static class ArenaPlaces
{
    /// <summary>Ce que l'endroit impose à ceux qui s'y battent.</summary>
    public static RoomRule RuleOf(ArenaPlace place) => place switch
    {
        ArenaPlace.Cistern => RoomRule.Tide,
        ArenaPlace.Mine => RoomRule.Dark,
        _ => RoomRule.None,
    };

    public const int MinRadius = 6;
    public const int MaxRadius = 9;

    /// <param name="center">Dalle du monde où se déroule le combat.</param>
    /// <param name="neighbors">Ses voisines (<c>null</c> hors du monde).</param>
    /// <param name="road">Une route passe ici.</param>
    /// <param name="ruins">Des ruines s'y dressent.</param>
    public static ArenaPlace Of(HexCell center, IEnumerable<HexCell?> neighbors, bool road, bool ruins)
        => ruins ? ArenaPlace.Ruins
            : road ? ArenaPlace.Road
            : center.Feature switch
            {
                HexFeature.Trees => ArenaPlace.Forest,
                HexFeature.Rock => ArenaPlace.Rocks,
                HexFeature.Hill => ArenaPlace.Hill,
                _ => neighbors.Any(n => n is { Terrain: HexTerrain.Water }) ? ArenaPlace.Shore : ArenaPlace.Plain,
            };

    /// <summary>
    /// Rayon de la zone de combat : une galerie est courte, une plaine est large, et une bataille à dix ne tient pas dans
    /// un terrain de duel. Avec trois pas par tour, il faut de la place pour s'approcher, contourner ou se tenir à distance.
    /// </summary>
    public static int Radius(ArenaPlace place, int fighters, IRandom random)
    {
        (int least, int most) = place switch
        {
            ArenaPlace.Cave => (6, 6),
            ArenaPlace.Forest or ArenaPlace.Rocks or ArenaPlace.Vault => (6, 7),
            ArenaPlace.Ruins or ArenaPlace.Shore or ArenaPlace.Cistern or ArenaPlace.Mine => (7, 7),
            _ => (7, 8),
        };
        int crowd = fighters >= 10 ? 2 : fighters >= 6 ? 1 : 0;
        return Math.Clamp(random.Next(least, most + 1) + crowd, MinRadius, MaxRadius);
    }

    /// <summary>
    /// Tire les places. Le hasard ne porte que sur ce que la rencontre laisse libre : le monstre reste du côté d'où il
    /// venait, l'écart reste celui de l'approche, les groupes restent groupés. Une meute qui surprend sa proie peut
    /// envoyer quelques-uns des siens sur son flanc.
    /// </summary>
    /// <param name="direction">Du héros vers le monstre, dans le monde.</param>
    /// <param name="worldDistance">Distance entre eux, en dalles.</param>
    /// <param name="radius">Rayon de la zone de combat.</param>
    /// <param name="monsters">Nombre de monstres.</param>
    /// <param name="allies">Nombre de compagnons du héros.</param>
    /// <param name="opening">Écart imposé par une surprise (voir <see cref="CombatArenaGenerator.Opening"/>).</param>
    /// <param name="flanks">La meute sait contourner.</param>
    /// <param name="random">Hasard du combat.</param>
    public static ArenaStarts Scatter(HexDirection direction, int worldDistance, int radius, int monsters, int allies, int? opening, bool flanks, IRandom random)
    {
        HexCoord way = HexCoord.Direction(direction);
        int gap = opening ?? Math.Clamp(3 + (2 * worldDistance) + random.Next(0, 3), 5, (radius * 2) - 3);
        int drift = 2 * Math.Max(1, radius - 3);
        List<HexCoord> inside = HexCoord.Range(HexCoord.Zero, radius - 1).OrderBy(c => c.Q).ThenBy(c => c.R).ToList();

        // Toutes les paires qui respectent l'écart et la direction, pas trop excentrées : on en tire une.
        var pairs = (from h in inside
                     from m in inside
                     where h.DistanceTo(m) == gap && Along(m - h, way) > 1.4f * gap && (h + m).DistanceTo(HexCoord.Zero) <= drift
                     select (Hero: h, Monster: m)).ToList();
        (HexCoord hero, HexCoord first) = pairs.Count > 0 ? pairs[random.Next(0, pairs.Count)] : CombatArenaGenerator.StartCells(direction, worldDistance, radius, opening);

        var taken = new HashSet<HexCoord> { hero, first };
        var foes = new List<HexCoord> { first };
        int aside = flanks && monsters >= 3 && random.Next(0, 100) < 50 ? monsters / 3 : 0;
        int near = Math.Max(2, gap - 1);
        foes.AddRange(Gather(first, monsters - 1 - aside, c => c.DistanceTo(hero) >= near));
        // Le flanc : ni devant ni derrière, et un peu plus loin, pour laisser un tour de réaction.
        List<HexCoord> sides = inside.Where(c => c.DistanceTo(hero) is var d && d >= Math.Max(3, near) && d <= gap + 2 && Math.Abs(Along(c - hero, way)) <= d).ToList();
        if (aside > 0 && sides.Count > 0)
        {
            foes.AddRange(Gather(sides[random.Next(0, sides.Count)], aside, c => c.DistanceTo(hero) >= Math.Max(3, near)));
        }

        foes.AddRange(Gather(first, monsters - foes.Count, _ => true));
        return new ArenaStarts(hero, foes, Gather(hero, allies, c => foes.All(f => f.DistanceTo(c) >= 2)));

        // Des places autour d'un point, au plus près mais pas toujours les mêmes.
        List<HexCoord> Gather(HexCoord around, int count, Func<HexCoord, bool> fits)
        {
            if (count <= 0)
            {
                return new List<HexCoord>();
            }

            List<HexCoord> free = inside.Where(c => !taken.Contains(c)).ToList();
            List<HexCoord> cells = free.Where(fits).Select(c => (Cell: c, Rank: (c.DistanceTo(around) * 10) + random.Next(0, 14))).OrderBy(c => c.Rank).Select(c => c.Cell).Take(count).ToList();
            // Trop de monde pour les règles : on se serre.
            cells.AddRange(free.Except(cells).OrderBy(c => c.DistanceTo(around)).Take(count - cells.Count));
            taken.UnionWith(cells);
            return cells;
        }
    }

    /// <summary>Avancée d'un écart dans une direction : 2 par case droit devant, 1 à 60 degrés.</summary>
    private static int Along(HexCoord delta, HexCoord way) => (delta.Q * way.Q) + (delta.R * way.R) + (delta.S * way.S);
}
