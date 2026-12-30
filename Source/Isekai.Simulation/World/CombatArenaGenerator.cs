using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;

namespace Isekai.Simulation.World;

/// <summary>
/// Crée la carte d'un combat à partir de la grande dalle du monde où il se déclenche.
/// </summary>
/// <remarks>
/// <para>
/// Deux échelles : en exploration, le monde est fait de très grandes dalles (une forêt, une
/// prairie, une colline…). Un combat se joue sur une carte à part, en petites cases, dont le
/// décor vient de la dalle : dans une dalle de forêt, beaucoup d'arbres qui coupent la vue et
/// le passage ; dans une prairie, presque rien ; sur une colline, des reliefs.
/// </para>
/// <para>
/// Le bord de la carte prend la couleur des dalles voisines : si le combat éclate en lisière
/// d'un lac ou d'une forêt, ce côté de la carte a de l'eau ou des arbres.
/// </para>
/// <para>
/// Les cases de départ des combattants restent dégagées, et le générateur garantit qu'elles se
/// rejoignent : aucun combat ne commence avec un monstre emmuré.
/// </para>
/// </remarks>
public static class CombatArenaGenerator
{
    /// <summary>Probabilités (sur 100) de chaque décor dans une petite case, selon la dalle.</summary>
    private readonly record struct Density(int Trees, int Rocks, int Hills);

    /// <summary>Part (sur 100) des arbres remplacés par une souche.</summary>
    private const int StumpShare = 45;

    /// <summary>Ce qui pousse ou traîne au hasard, avant que l'endroit ne pose ses propres obstacles.</summary>
    private static Density DensityOf(ArenaPlace place, HexCell center) => place switch
    {
        ArenaPlace.Forest => new Density(Trees: 30, Rocks: 4, Hills: 0),
        ArenaPlace.Rocks => new Density(Trees: 3, Rocks: 7, Hills: 0),
        ArenaPlace.Hill => new Density(Trees: 9, Rocks: 5, Hills: 0),
        ArenaPlace.Shore => new Density(Trees: 6, Rocks: 6, Hills: 0),
        ArenaPlace.Road => new Density(Trees: 8, Rocks: 3, Hills: 0),
        ArenaPlace.Ruins => new Density(Trees: 5, Rocks: 5, Hills: 0),
        ArenaPlace.Cave => new Density(Trees: 0, Rocks: 5, Hills: 0),
        ArenaPlace.Vault => new Density(Trees: 0, Rocks: 2, Hills: 0),
        ArenaPlace.Cistern => new Density(Trees: 0, Rocks: 3, Hills: 0),
        ArenaPlace.Mine => new Density(Trees: 0, Rocks: 6, Hills: 0),
        _ => DensityOf(center),
    };

    private static Density DensityOf(HexCell worldCell) => worldCell.Feature switch
    {
        HexFeature.Trees => new Density(Trees: 30, Rocks: 4, Hills: 0),
        HexFeature.Rock => new Density(Trees: 3, Rocks: 18, Hills: 0),
        HexFeature.Hill => new Density(Trees: 10, Rocks: 4, Hills: 12),
        _ => new Density(Trees: 5, Rocks: 4, Hills: 0),
    };

    /// <param name="center">Dalle du monde où se déroule le combat.</param>
    /// <param name="neighbors">Ses 6 voisines, dans l'ordre de <see cref="HexDirection"/> (<c>null</c> hors du monde).</param>
    /// <param name="combatRadius">Rayon de la zone de combat proprement dite.</param>
    /// <param name="dressingRadius">Rayon total affiché : au-delà de la zone de combat, simple décor.</param>
    /// <param name="seed">Graine : même graine, même carte.</param>
    /// <param name="keepClear">Cases de départ des combattants, à garder libres et reliées.</param>
    /// <param name="place">Où l'on se bat ; par défaut, ce que dit la dalle.</param>
    public static HexMap Generate(HexCell center, IReadOnlyList<HexCell?> neighbors, int combatRadius, int dressingRadius, int seed, IReadOnlyCollection<HexCoord> keepClear, ArenaPlace? place = null)
    {
        ArenaPlace where = place ?? ArenaPlaces.Of(center, neighbors, road: false, ruins: false);
        bool under = where is ArenaPlace.Cave or ArenaPlace.Vault or ArenaPlace.Cistern or ArenaPlace.Mine;
        var random = new SeededRandom(seed);
        var map = new HexMap();
        int edge = Math.Max(1, combatRadius - 1);

        foreach (HexCoord cell in HexCoord.Range(HexCoord.Zero, Math.Max(combatRadius, dressingRadius)))
        {
            int distance = cell.DistanceTo(HexCoord.Zero);
            HexCell? biome = null;

            // En bordure, la dalle voisine de ce côté prend le relais une case sur deux.
            if (!under && distance >= edge && SectorOf(cell) is { } side && side < neighbors.Count && neighbors[side] is { } neighbor && random.Next(0, 100) < 55)
            {
                biome = neighbor;
            }

            map[cell] = biome is { Terrain: HexTerrain.Water }
                ? new HexCell(HexTerrain.Water)
                : new HexCell(where is ArenaPlace.Vault or ArenaPlace.Cistern ? HexTerrain.Path : HexTerrain.Grass, Roll(biome is { } bordering ? DensityOf(bordering) : DensityOf(where, center), random));
        }

        Shape(map, where, neighbors, combatRadius, random);

        foreach (HexCoord cell in keepClear)
        {
            Clear(map, cell);
        }

        ConnectStarts(map, keepClear, combatRadius);
        OpenAWayOut(map, keepClear, combatRadius);
        if (where == ArenaPlace.Cistern)
        {
            RaiseIsland(map, combatRadius, random);
        }

        if (where == ArenaPlace.Mine)
        {
            SetBraziers(map, keepClear, combatRadius, random);
        }

        // Un versant a déjà son relief ; un dallage n'en a pas.
        if (where is not (ArenaPlace.Hill or ArenaPlace.Vault or ArenaPlace.Cistern or ArenaPlace.Mine))
        {
            AddMounds(map, keepClear, combatRadius, random);
        }

        ClearSurroundings(map, combatRadius);
        return map;
    }

    /// <summary>
    /// Autour du terrain, rien qui ressemble à une chose dont on pourrait se servir : ni rocher, ni caisse, ni souche.
    /// Il ne reste que des arbres, à deux cases du bord. Aucun tirage : le terrain lui-même ne change pas.
    /// </summary>
    private static void ClearSurroundings(HexMap map, int combatRadius)
    {
        foreach (HexCoord cell in map.Coords.ToList())
        {
            int beyond = cell.DistanceTo(HexCoord.Zero) - combatRadius;
            if (beyond > 0 && map[cell].Feature != HexFeature.None && (beyond < 2 || map[cell].Feature != HexFeature.Trees))
            {
                map[cell] = map[cell] with { Feature = HexFeature.None };
            }
        }
    }

    /// <summary>
    /// Une ou deux buttes dans la zone de combat (§7.5 : hauteur). Le surplomb allonge les tirs et
    /// renforce les coups ; les buttes ne gênent pas la marche. Les cases de départ restent au sol.
    /// </summary>
    private static void AddMounds(HexMap map, IReadOnlyCollection<HexCoord> keepClear, int combatRadius, IRandom random)
    {
        var candidates = HexCoord.Range(HexCoord.Zero, Math.Max(1, combatRadius - 2))
            .Where(c => c != HexCoord.Zero && map.IsWalkable(c) && !keepClear.Contains(c))
            .ToList();
        int mounds = candidates.Count == 0 ? 0 : random.Next(1, 3);
        for (int i = 0; i < mounds; i++)
        {
            HexCoord top = candidates[random.Next(0, candidates.Count)];
            int height = random.Next(0, 100) < 25 ? 2 : 1;
            map[top] = map[top] with { Height = height };
            foreach (HexCoord side in top.Neighbors().Where(c => map.IsWalkable(c) && !keepClear.Contains(c) && c.DistanceTo(HexCoord.Zero) < combatRadius))
            {
                if (random.Next(0, 100) < 50 && map[side].Height < height)
                {
                    map[side] = map[side] with { Height = height - 1 == 0 ? 1 : height - 1 };
                }
            }
        }
    }

    /// <summary>Direction (0 à 5) du côté de la carte où se trouve la case.</summary>
    private static int? SectorOf(HexCoord cell)
    {
        if (cell == HexCoord.Zero)
        {
            return null;
        }

        // Produit scalaire en coordonnées cubiques : la direction la plus alignée avec la case.
        int best = 0;
        int bestDot = int.MinValue;
        for (int i = 0; i < 6; i++)
        {
            HexCoord d = HexCoord.Direction((HexDirection)i);
            int dot = cell.Q * d.Q + cell.R * d.R + cell.S * d.S;
            if (dot > bestDot)
            {
                bestDot = dot;
                best = i;
            }
        }

        return best;
    }

    private static HexFeature Roll(Density density, IRandom random)
    {
        int roll = random.Next(0, 100);
        if (roll < density.Trees)
        {
            // Une bonne part de souches : la forêt gêne la marche sans cacher tout le combat.
            return random.Next(0, 100) < StumpShare ? HexFeature.Stump : HexFeature.Trees;
        }

        roll -= density.Trees;
        if (roll < density.Rocks)
        {
            return HexFeature.Rock;
        }

        roll -= density.Rocks;
        return roll < density.Hills ? HexFeature.Hill : HexFeature.None;
    }

    /// <summary>
    /// Garantit un chemin entre la première case de départ et chacune des autres, dans la zone
    /// de combat : si le décor les sépare, on dégage la ligne droite entre elles.
    /// </summary>
    private static void ConnectStarts(HexMap map, IReadOnlyCollection<HexCoord> starts, int combatRadius)
    {
        if (starts.Count < 2)
        {
            return;
        }

        HexCoord origin = starts.First();
        HexMap Zone() => map.Extract(HexCoord.Zero, combatRadius);
        foreach (HexCoord target in starts.Skip(1))
        {
            if (HexPathfinder.FindPath(Zone(), origin, target) is not null)
            {
                continue;
            }

            foreach (HexCoord cell in HexCoord.Line(origin, target))
            {
                Clear(map, cell);
            }
        }
    }

    /// <summary>On peut toujours fuir (§8.2) : au moins un chemin mène au bord.</summary>
    private static void OpenAWayOut(HexMap map, IReadOnlyCollection<HexCoord> starts, int combatRadius)
    {
        if (starts.Count == 0)
        {
            return;
        }

        HexCoord origin = starts.First();
        HexMap zone = map.Extract(HexCoord.Zero, combatRadius);
        if (zone.BorderCells().Any(c => c == origin || HexPathfinder.FindPath(zone, origin, c) is not null))
        {
            return;
        }

        HexCoord way = HexCoord.Range(HexCoord.Zero, combatRadius).Where(c => c.DistanceTo(HexCoord.Zero) == combatRadius)
            .OrderBy(c => c.DistanceTo(origin)).ThenBy(c => c.Q).ThenBy(c => c.R).First();
        foreach (HexCoord cell in HexCoord.Line(origin, way))
        {
            Clear(map, cell);
        }
    }

    /// <summary>
    /// Le socle de la citerne et ses deux chaussées, qui mènent aux sorties : tout cela reste au sec, et l'on peut donc
    /// toujours fuir, même quand l'eau a pris le reste.
    /// </summary>
    private static void RaiseIsland(HexMap map, int radius, IRandom random)
    {
        HexCoord way = HexCoord.Direction((HexDirection)random.Next(0, 6));
        foreach (HexCoord cell in HexCoord.Range(HexCoord.Zero, 2).Concat(HexCoord.Line(way * -radius, way * radius)).Distinct())
        {
            map[cell] = map[cell] with { Feature = HexFeature.None, Height = 1 };
        }
    }

    /// <summary>Trois braseros en triangle : allumés tous les trois, il ne reste presque plus d'ombre.</summary>
    private static void SetBraziers(HexMap map, IReadOnlyCollection<HexCoord> keepClear, int radius, IRandom random)
    {
        int turn = random.Next(0, 2);
        for (int i = 0; i < 3; i++)
        {
            HexCoord wanted = HexCoord.Direction((HexDirection)((turn + (i * 2)) % 6)) * (radius - 2);
            // Une case au large : un brasero ne doit couper personne des autres.
            HexCoord? spot = HexCoord.Range(wanted, 2).Where(c => !keepClear.Contains(c) && map.IsWalkable(c) && c.DistanceTo(HexCoord.Zero) < radius && c.Neighbors().Count(map.IsWalkable) >= 5)
                .OrderBy(c => c.DistanceTo(wanted)).ThenBy(c => c.Q).ThenBy(c => c.R).Cast<HexCoord?>().FirstOrDefault();
            if (spot is { } cell)
            {
                map[cell] = map[cell] with { Feature = HexFeature.Brazier };
            }
        }
    }

    /// <summary>Retire ce qui encombre une case. L'eau redevient de la terre ; un chemin et une pente restent ce qu'ils sont.</summary>
    private static void Clear(HexMap map, HexCoord cell)
        => map[cell] = map.TryGet(cell, out HexCell was) && was.Terrain != HexTerrain.Water ? was with { Feature = HexFeature.None } : new HexCell(HexTerrain.Grass);

    // ───────────────────────────── Ce que chaque endroit a de particulier ─────────────────────────────

    private static void Shape(HexMap map, ArenaPlace place, IReadOnlyList<HexCell?> neighbors, int radius, IRandom random)
    {
        HexCoord way = HexCoord.Direction((HexDirection)random.Next(0, 6));
        HexCoord Near(int far)
        {
            List<HexCoord> cells = HexCoord.Range(HexCoord.Zero, Math.Max(1, far)).ToList();
            return cells[random.Next(0, cells.Count)];
        }

        void Put(HexCoord cell, HexFeature feature)
        {
            if (map.TryGet(cell, out HexCell was) && was.Terrain != HexTerrain.Water)
            {
                map[cell] = was with { Feature = feature };
            }
        }

        // Un tas : une case et quelques voisines.
        void Heap(HexCoord at, HexFeature feature, int more)
        {
            Put(at, feature);
            for (int i = 0; i < more; i++)
            {
                Put(at.Neighbor((HexDirection)random.Next(0, 6)), feature);
            }
        }

        switch (place)
        {
            case ArenaPlace.Forest:
                // Une clairière : de quoi manœuvrer, que l'on y commence ou qu'il faille la gagner.
                HexCoord glade = Near(radius - 2);
                foreach (HexCoord cell in HexCoord.Range(glade, 1 + random.Next(0, 2)))
                {
                    Put(cell, HexFeature.None);
                }

                break;
            case ArenaPlace.Rocks:
                for (int i = 0; i < radius - 1; i++)
                {
                    Heap(Near(radius), HexFeature.Rock, random.Next(1, 4));
                }

                break;
            case ArenaPlace.Hill:
                foreach (HexCoord cell in map.Coords.ToList())
                {
                    int up = Along(cell, way);
                    int height = up >= radius ? 2 : up >= 1 ? 1 : 0;
                    map[cell] = map[cell].Terrain == HexTerrain.Water ? map[cell] : map[cell] with { Height = height };
                }

                break;
            case ArenaPlace.Shore:
                List<int> wet = Enumerable.Range(0, Math.Min(6, neighbors.Count)).Where(i => neighbors[i] is { Terrain: HexTerrain.Water }).ToList();
                foreach (HexCoord cell in map.Coords.ToList())
                {
                    // La rive avance et recule : l'eau prend au plus les deux dernières rangées de son côté.
                    if (wet.Any(i => Along(cell, HexCoord.Direction((HexDirection)i)) >= (2 * radius) - 4 + (2 * random.Next(0, 3))))
                    {
                        map[cell] = new HexCell(HexTerrain.Water);
                    }
                }

                break;
            case ArenaPlace.Road:
                int shift = random.Next(-1, 2);
                HexCoord side = HexCoord.Direction((HexDirection)(((int)CombatArenaGenerator.DirectionBetween(HexCoord.Zero, way) + 1) % 6));
                foreach (HexCoord cell in HexCoord.Line((side * shift) - (way * (radius + 8)), (side * shift) + (way * (radius + 8))).SelectMany(c => new[] { c, c + side }))
                {
                    if (map.Contains(cell))
                    {
                        map[cell] = new HexCell(HexTerrain.Path);
                    }
                }

                // Une carriole y a perdu une partie de son chargement.
                HexCoord spill = (side * (shift + (random.Next(0, 2) == 0 ? -1 : 2))) + (way * random.Next(-2, 3));
                Heap(spill, HexFeature.Crate, random.Next(0, 2));
                break;
            case ArenaPlace.Ruins:
            case ArenaPlace.Vault:
                Walls(map, place == ArenaPlace.Vault ? HexCoord.Zero : Near(1), place == ArenaPlace.Vault ? radius - 1 : random.Next(2, 4), place == ArenaPlace.Vault ? 35 : 55, random);
                Heap(Near(radius - 1), place == ArenaPlace.Vault ? HexFeature.Crate : HexFeature.Rock, random.Next(0, 3));
                break;
            case ArenaPlace.Mine:
                // Des étais qui coupent la vue, des caisses de minerai.
                for (int i = 0; i < radius - 1; i++)
                {
                    Put(Near(radius - 1), i % 2 == 0 ? HexFeature.Wall : HexFeature.Crate);
                }

                break;
            case ArenaPlace.Cave:
                // Des éboulis au pied des parois ; le milieu reste praticable.
                foreach (HexCoord cell in map.Coords.Where(c => c.DistanceTo(HexCoord.Zero) >= radius - 1).ToList())
                {
                    if (random.Next(0, 100) < (cell.DistanceTo(HexCoord.Zero) >= radius ? 45 : 15))
                    {
                        Put(cell, HexFeature.Rock);
                    }
                }

                Heap(Near(radius - 2), HexFeature.Rock, random.Next(0, 2));
                break;
        }
    }

    /// <summary>Les restes d'une salle à six côtés : des pans de mur, jamais d'un seul tenant.</summary>
    private static void Walls(HexMap map, HexCoord center, int size, int share, IRandom random)
    {
        foreach (HexCoord cell in map.Coords.Where(c => c.DistanceTo(center) == size).ToList())
        {
            HexCell was = map[cell];
            if (was.Terrain != HexTerrain.Water)
            {
                map[cell] = new HexCell(was.Terrain, random.Next(0, 100) < share ? HexFeature.Wall : HexFeature.None);
            }
        }

        foreach (HexCoord cell in map.Coords.Where(c => c.DistanceTo(center) < size && map[c].Terrain != HexTerrain.Water).ToList())
        {
            // Dedans, le dallage tient encore.
            map[cell] = new HexCell(HexTerrain.Path, map[cell].Feature is HexFeature.Trees ? HexFeature.None : map[cell].Feature);
        }
    }

    private static int Along(HexCoord cell, HexCoord way) => (cell.Q * way.Q) + (cell.R * way.R) + (cell.S * way.S);

    /// <summary>Plus rapide que cela à la charge (m/s), une créature a déjà pris de l'avance quand le combat commence.</summary>
    public const float PounceSpeed = 5.8f;

    /// <summary>Plus lente que cela, on la voit venir : le héros qui marche fait 4,2.</summary>
    public const float LumberSpeed = 4.3f;

    /// <summary>
    /// Écart de départ, en cases, quand une créature attaque la première. Une bête rapide est à un tour du héros,
    /// un golem a encore du chemin ; entre les arbres, les rochers ou dans une galerie, on la voit arriver plus tard.
    /// </summary>
    /// <param name="chaseSpeed">Vitesse de charge, en m/s.</param>
    /// <param name="closed">Terrain qui cache l'approche.</param>
    /// <returns>1 : au contact.</returns>
    public static int Opening(float chaseSpeed, bool closed)
        => Math.Max(1, 5 + (chaseSpeed >= PounceSpeed ? -1 : chaseSpeed <= LumberSpeed ? 1 : 0) - (closed ? 1 : 0));

    /// <summary>
    /// Cases de départ : le héros et le premier monstre face à face, de part et d'autre du
    /// centre, dans la direction où le monstre se trouvait dans le monde. Plus ils étaient loin
    /// en exploration, plus ils commencent écartés.
    /// </summary>
    /// <param name="direction">Direction du héros vers le monstre dans le monde.</param>
    /// <param name="worldDistance">Distance en dalles entre eux (1 = dalles voisines).</param>
    /// <param name="combatRadius">Rayon de la zone de combat.</param>
    /// <param name="opening">Écart imposé par une attaque surprise (voir <see cref="Opening"/>) ; sinon, il vient de la distance.</param>
    public static (HexCoord Hero, HexCoord Monster) StartCells(HexDirection direction, int worldDistance, int combatRadius, int? opening = null)
    {
        int separation = opening ?? Math.Clamp(2 + 2 * worldDistance, 3, combatRadius * 2 - 2);
        int heroSide = separation / 2;
        HexCoord step = HexCoord.Direction(direction);
        return (HexCoord.Zero - step * heroSide, HexCoord.Zero + step * (separation - heroSide));
    }

    /// <summary>
    /// Cases de départ d'un groupe de monstres (une meute) : le premier sur
    /// <paramref name="anchor"/>, les autres serrés autour, sans coller au héros.
    /// </summary>
    public static List<HexCoord> GroupCells(HexCoord anchor, HexCoord hero, int count, int combatRadius)
    {
        var cells = new List<HexCoord> { anchor };
        cells.AddRange(HexCoord.Range(anchor, 2)
            .Where(c => c != anchor && c.DistanceTo(HexCoord.Zero) < combatRadius && c.DistanceTo(hero) >= 2)
            .OrderBy(c => c.DistanceTo(anchor))
            .ThenByDescending(c => c.DistanceTo(hero))
            .ThenBy(c => c.Q)
            .ThenBy(c => c.R)
            .Take(Math.Max(0, count - 1)));
        return cells;
    }

    /// <summary>
    /// Cases de départ proposées au joueur pendant la préparation : sa case prévue et ses
    /// voisines, praticables, libres, dans la zone de combat (hors bord de sortie) et pas au
    /// contact d'un ennemi (on ne commence pas collé à un monstre).
    /// </summary>
    /// <param name="arena">Carte du combat.</param>
    /// <param name="start">Case de départ prévue (toujours proposée).</param>
    /// <param name="enemies">Cases des ennemis.</param>
    /// <param name="combatRadius">Rayon de la zone de combat.</param>
    public static List<HexCoord> StartChoices(HexMap arena, HexCoord start, IReadOnlyCollection<HexCoord> enemies, int combatRadius)
    {
        var choices = new List<HexCoord> { start };
        choices.AddRange(start.Neighbors()
            .Where(c => arena.IsWalkable(c) && c.DistanceTo(HexCoord.Zero) < combatRadius)
            .Where(c => enemies.All(e => e.DistanceTo(c) >= 2))
            .OrderBy(c => c.Q)
            .ThenBy(c => c.R));
        return choices;
    }

    /// <summary>Direction (parmi les 6) qui va le mieux de <paramref name="from"/> vers <paramref name="to"/>.</summary>
    public static HexDirection DirectionBetween(HexCoord from, HexCoord to)
    {
        List<HexCoord> line = HexCoord.Line(from, to);
        HexCoord step = line.Count > 1 ? line[1] - from : HexCoord.Direction(HexDirection.East);
        for (int i = 0; i < 6; i++)
        {
            if (HexCoord.Direction((HexDirection)i) == step)
            {
                return (HexDirection)i;
            }
        }

        return HexDirection.East;
    }
}
