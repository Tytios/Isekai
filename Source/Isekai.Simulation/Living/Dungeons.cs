using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;

namespace Isekai.Simulation.Living;

/// <summary>Où en est un donjon (sauvegardé tel quel).</summary>
/// <param name="Id">Lequel.</param>
/// <param name="Rooms">Salles vidées, une par bit, de l'entrée vers le fond.</param>
/// <param name="Looted">Le coffre du fond est ouvert.</param>
/// <param name="EmptyAt">Temps de jeu où la dernière salle est tombée.</param>
/// <param name="Times">Combien de fois d'autres s'y sont réinstallés.</param>
public sealed record DungeonState(string Id, int Rooms = 0, bool Looted = false, double? EmptyAt = null, int Times = 0)
{
    public bool IsCleared(int room) => (Rooms & (1 << room)) != 0;

    /// <summary>Une salle de moins.</summary>
    /// <param name="room">Son rang depuis l'entrée.</param>
    /// <param name="count">Nombre de salles.</param>
    /// <param name="now">Temps de jeu.</param>
    public DungeonState Clear(int room, int count, double now)
    {
        int rooms = Rooms | (1 << room);
        return this with { Rooms = rooms, EmptyAt = rooms == (1 << count) - 1 ? EmptyAt ?? now : null };
    }
}

/// <summary>
/// Les donjons (demande de l'auteur du 25/12/2026) : des lieux fixes, bâtis ou creusés jadis, chacun avec ses occupants.
/// On y descend quand on veut, on remonte quand on peut ; ce qu'on a vidé reste vide… un temps.
/// </summary>
public static class Dungeons
{
    /// <summary>Jours avant que d'autres s'installent dans un donjon vidé.</summary>
    public const double ReturnDays = 8;

    /// <summary>Les nouveaux occupants sont plus forts, mais pas sans fin.</summary>
    public const int MaxHardening = 4;

    public const int MinRooms = 3;
    public const int MaxRooms = 6;

    /// <summary>
    /// Place les entrées, chacune à sa distance du départ : les plus dures sont les plus loin. Même graine, mêmes lieux.
    /// </summary>
    /// <param name="cellAt">Le monde.</param>
    /// <param name="distances">Distance voulue de chaque donjon, en dalles.</param>
    /// <param name="seed">Graine du monde.</param>
    /// <param name="isFree">Dalle où rien d'autre ne se trouve.</param>
    public static IReadOnlyList<HexCoord> Place(Func<HexCoord, HexCell> cellAt, IReadOnlyList<int> distances, int seed, Func<HexCoord, bool> isFree)
    {
        var placed = new List<HexCoord>();
        for (int i = 0; i < distances.Count; i++)
        {
            SeededRandom random = Draw.For(seed, "dungeon", i);
            // De proche en proche autour de la distance voulue, jusqu'à trouver une place à l'écart des autres.
            for (int slack = 1; placed.Count == i; slack++)
            {
                List<HexCoord> free = HexCoord.Range(HexCoord.Zero, distances[i] + slack)
                    .Where(c => c.DistanceTo(HexCoord.Zero) >= distances[i] - slack && cellAt(c).Terrain != HexTerrain.Water && isFree(c))
                    .Where(c => placed.All(p => p.DistanceTo(c) >= 4))
                    .OrderBy(c => c.Q).ThenBy(c => c.R).ToList();
                // Un donjon s'ouvre dans la pierre, quand il y en a.
                List<HexCoord> rocky = free.Where(c => cellAt(c).Feature is HexFeature.Rock or HexFeature.Hill).ToList();
                List<HexCoord> choices = rocky.Count > 0 ? rocky : free;
                if (choices.Count > 0)
                {
                    placed.Add(choices[random.Next(0, choices.Count)]);
                }
                else if (slack > 30)
                {
                    return placed;
                }
            }
        }

        return placed;
    }

    /// <summary>Le donjon tel qu'on le trouve en arrivant : vidé depuis longtemps, il s'est repeuplé.</summary>
    public static DungeonState Refill(DungeonState state, double now, double dayLength)
        => state.EmptyAt is { } empty && now >= empty + (ReturnDays * dayLength) ? new DungeonState(state.Id, Times: state.Times + 1) : state;

    public static int Hardening(int times) => Math.Clamp(times, 0, MaxHardening);

    /// <summary>Occupants d'une salle : ils sont plus nombreux vers le fond ; dans la dernière, le maître compte.</summary>
    /// <param name="room">Rang de la salle.</param>
    /// <param name="rooms">Nombre de salles.</param>
    /// <param name="crowd">Taille ordinaire d'un groupe de cette espèce.</param>
    /// <param name="random">Tirage.</param>
    public static int Dwellers(int room, int rooms, int crowd, IRandom random)
        => Math.Clamp(room == rooms - 1 ? crowd : crowd - (room == 0 ? 1 : 0) + random.Next(0, 2), 1, DenPlan.MaxPosts);

    /// <summary>Le coffre du fond, en cuivre.</summary>
    public static int Hoard(int level, int times) => (int)Math.Round((30 + (14 * level)) * (times == 0 ? 1 : 0.5));
}
