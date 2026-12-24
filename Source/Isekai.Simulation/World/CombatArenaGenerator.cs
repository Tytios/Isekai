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
    public static HexMap Generate(HexCell center, IReadOnlyList<HexCell?> neighbors, int combatRadius, int dressingRadius, int seed, IReadOnlyCollection<HexCoord> keepClear)
    {
        var random = new SeededRandom(seed);
        var map = new HexMap();
        int edge = Math.Max(1, combatRadius - 1);

        foreach (HexCoord cell in HexCoord.Range(HexCoord.Zero, Math.Max(combatRadius, dressingRadius)))
        {
            int distance = cell.DistanceTo(HexCoord.Zero);
            HexCell biome = center;

            // En bordure, la dalle voisine de ce côté prend le relais une case sur deux.
            if (distance >= edge && SectorOf(cell) is { } side && side < neighbors.Count && neighbors[side] is { } neighbor && random.Next(0, 100) < 55)
            {
                biome = neighbor;
            }

            map[cell] = biome.Terrain == HexTerrain.Water
                ? new HexCell(HexTerrain.Water)
                : new HexCell(HexTerrain.Grass, Roll(DensityOf(biome), random));
        }

        foreach (HexCoord cell in keepClear)
        {
            map[cell] = new HexCell(HexTerrain.Grass);
        }

        ConnectStarts(map, keepClear, combatRadius);
        AddMounds(map, keepClear, combatRadius, random);
        return map;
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
                map[cell] = new HexCell(HexTerrain.Grass);
            }
        }
    }

    /// <summary>Plus rapide que cela à la charge (m/s), une créature a déjà bondi quand le combat commence.</summary>
    public const float PounceSpeed = 5.8f;

    /// <summary>Plus lente que cela, on la voit venir : le héros qui marche fait 4,2.</summary>
    public const float LumberSpeed = 4.3f;

    /// <summary>
    /// Écart de départ, en cases, quand une créature attaque la première. Une bête rapide est déjà sur le héros, un
    /// golem a encore du chemin ; entre les arbres, les rochers ou dans une galerie, on la voit arriver trop tard.
    /// </summary>
    /// <param name="chaseSpeed">Vitesse de charge, en m/s.</param>
    /// <param name="closed">Terrain qui cache l'approche.</param>
    /// <returns>1 : au contact.</returns>
    public static int Opening(float chaseSpeed, bool closed)
        => Math.Max(1, 3 + (chaseSpeed >= PounceSpeed ? -1 : chaseSpeed <= LumberSpeed ? 1 : 0) - (closed ? 1 : 0));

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
