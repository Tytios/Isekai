using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.AI;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;

namespace Isekai.Simulation.World;

/// <summary>Résultat d'un combat joué sans joueur.</summary>
/// <param name="Winner">Camp vainqueur (<c>null</c> si personne ne reste debout).</param>
/// <param name="Combatants">Les combattants, avec leurs PV de fin de combat.</param>
/// <param name="Rounds">Nombre de tours joués.</param>
public sealed record SkirmishResult(Team? Winner, IReadOnlyList<Combatant> Combatants, int Rounds);

/// <summary>
/// La vie du monde hors du héros (notes de conception §9 et §10) : combats entre aventuriers et
/// monstres, querelles de territoire entre espèces, déplacements des groupes.
/// </summary>
/// <remarks>
/// <para>
/// Ces combats ne sont pas joués à l'écran : ils sont calculés en entier par les <b>mêmes
/// règles</b> que ceux du héros (<see cref="CombatSession"/>), chaque camp étant mené par
/// <see cref="MonsterBrain"/>. L'affichage n'en montre qu'une courte mêlée, puis le résultat.
/// Ainsi, un loup qui a perdu des PV contre un slime arrive blessé face au héros.
/// </para>
/// <para>
/// Plus tard, c'est le serveur qui fera vivre le monde (§12) ; ce code n'a pas besoin de Godot.
/// </para>
/// </remarks>
public static class WorldLife
{
    /// <summary>Garde-fou : un combat qui s'éternise est arrêté (aucun vainqueur).</summary>
    public const int MaxSkirmishRounds = 40;

    /// <summary>Rayon de l'arène neutre où se jouent ces combats.</summary>
    public const int SkirmishArenaRadius = 4;

    /// <summary>
    /// Joue entièrement un combat sans joueur. Les combattants doivent déjà être placés sur
    /// l'arène (voir <see cref="SkirmishArena"/> et <see cref="SkirmishStarts"/>).
    /// </summary>
    public static SkirmishResult ResolveSkirmish(HexMap arena, IEnumerable<Combatant> combatants, CombatRules rules, IRandom random)
    {
        var session = new CombatSession(arena, combatants, rules, random);
        session.Start();

        // Chaque tour est joué d'un bloc par l'IA ; le garde-fou évite toute boucle sans fin.
        for (int guard = 0; !session.IsOver && session.Round <= MaxSkirmishRounds && guard < 10_000; guard++)
        {
            if (session.Current is not { } current)
            {
                break;
            }

            MonsterBrain.PlayTurn(session, current);
        }

        return new SkirmishResult(session.IsOver ? session.WinningTeam : null, session.Combatants, session.Round);
    }

    /// <summary>Arène neutre (prairie ronde) pour les combats calculés hors écran.</summary>
    public static HexMap SkirmishArena()
    {
        var map = new HexMap();
        foreach (HexCoord cell in HexCoord.Range(HexCoord.Zero, SkirmishArenaRadius))
        {
            map[cell] = new HexCell(HexTerrain.Grass);
        }

        return map;
    }

    /// <summary>
    /// Cases de départ d'un camp : en ligne, à 2 cases du centre, du côté <paramref name="side"/>
    /// (0 ou 1). Les deux camps se font face.
    /// </summary>
    public static IReadOnlyList<HexCoord> SkirmishStarts(int side, int count)
    {
        int q = side == 0 ? -2 : 2;
        var cells = new List<HexCoord>();
        for (int i = 0; cells.Count < count && i < 2 * SkirmishArenaRadius; i++)
        {
            // 0, 1, -1, 2, -2… : on remplit autour de la ligne centrale.
            int offset = (i + 1) / 2 * (i % 2 == 0 ? -1 : 1);
            var cell = new HexCoord(q, offset - (q / 2));
            if (cell.DistanceTo(HexCoord.Zero) <= SkirmishArenaRadius)
            {
                cells.Add(cell);
            }
        }

        return cells;
    }

    /// <summary>
    /// Querelle de territoire : deux monstres d'espèces différentes, côte à côte, dont l'un est
    /// entré sur le territoire de l'autre (à <paramref name="radiusB"/> dalles de son repaire, et
    /// inversement).
    /// </summary>
    public static bool IsTerritorialClash(string speciesA, HexCoord cellA, HexCoord homeA, int radiusA, string speciesB, HexCoord cellB, HexCoord homeB, int radiusB)
        => speciesA != speciesB
           && cellA.DistanceTo(cellB) <= 1
           && (cellA.DistanceTo(homeB) <= radiusB || cellB.DistanceTo(homeA) <= radiusA);

    /// <summary>
    /// Prochain pas vers une destination (chemin le plus court en évitant les cases occupées),
    /// ou <c>null</c> si elle est atteinte ou inaccessible.
    /// </summary>
    public static HexCoord? StepToward(HexMap map, HexCoord from, HexCoord to, ISet<HexCoord> occupied)
    {
        if (from == to)
        {
            return null;
        }

        List<HexCoord>? path = HexPathfinder.FindPath(map, from, to, c => c != to && occupied.Contains(c));
        // Le chemin ne contient pas la case de départ : son premier élément est le prochain pas.
        return path is { Count: > 0 } && !occupied.Contains(path[0]) ? path[0] : null;
    }

    /// <summary>
    /// Place des ruines sur des dalles de prairie, loin les unes des autres et des
    /// <paramref name="avoid"/> (départ, camp, repaires). Déterminé par la graine.
    /// </summary>
    /// <param name="map">Le monde.</param>
    /// <param name="count">Nombre de ruines voulues (moins s'il manque de place).</param>
    /// <param name="seed">Graine.</param>
    /// <param name="avoid">Dalles à éviter, ainsi que leurs voisines.</param>
    public static IReadOnlyList<HexCoord> PlaceRuins(HexMap map, int count, int seed, IReadOnlyCollection<HexCoord> avoid)
    {
        var random = new SeededRandom(seed);
        List<HexCoord> candidates = map.Coords
            .Where(c => map[c] is { Terrain: HexTerrain.Grass, Feature: HexFeature.None })
            .Where(c => avoid.All(a => a.DistanceTo(c) > 1))
            .OrderBy(c => c.Q).ThenBy(c => c.R)
            .ToList();
        random.Shuffle(candidates);

        var ruins = new List<HexCoord>();
        foreach (HexCoord cell in candidates)
        {
            if (ruins.Count >= count)
            {
                break;
            }

            if (ruins.All(r => r.DistanceTo(cell) >= 4))
            {
                ruins.Add(cell);
            }
        }

        return ruins;
    }
}
