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
/// <param name="Population">Occupants, maître compris (−1 : personne n'a encore compté).</param>
/// <param name="Growth">Part du prochain occupant déjà « faite ».</param>
/// <param name="CrewDay">Dernier jour où le héros y a croisé un groupe.</param>
/// <param name="LeftAt">Temps de jeu où le héros en est ressorti sans avoir battu le maître (<c>null</c> : rien d'entamé).</param>
/// <param name="Sides">Passages de côté : un bit par recoin déjà visité, et huit rangs plus haut un bit par recoin sans gardien.</param>
public sealed record DungeonState(string Id, int Rooms = 0, bool Looted = false, double? EmptyAt = null, int Times = 0, int Population = -1, double Growth = 0, int CrewDay = -1, int Sides = 0, double? LeftAt = null)
{
    public bool IsCleared(int room) => (Rooms & (1 << room)) != 0;

    /// <summary>Ce recoin a-t-il déjà donné ce qu'il avait ?</summary>
    public bool IsSpent(int side) => (Sides & (1 << side)) != 0;

    /// <summary>Plus personne ne garde ce recoin.</summary>
    public bool IsUnguarded(int side) => (Sides & (256 << side)) != 0;

    public DungeonState Spend(int side) => this with { Sides = Sides | (1 << side) };

    public DungeonState Unguard(int side) => this with { Sides = Sides | (256 << side) };

    /// <summary>Une salle de moins.</summary>
    /// <param name="room">Son rang depuis l'entrée.</param>
    /// <param name="count">Nombre de salles.</param>
    /// <param name="now">Temps de jeu.</param>
    public DungeonState Clear(int room, int count, double now)
    {
        int rooms = Rooms | (1 << room);
        return this with { Rooms = rooms, EmptyAt = rooms == (1 << count) - 1 ? EmptyAt ?? now : null, Population = rooms == (1 << count) - 1 ? 0 : Population };
    }
}

/// <summary>
/// Les donjons (demande de l'auteur du 25/12/2026) : des lieux fixes, bâtis ou creusés jadis, chacun avec ses occupants.
/// On y descend quand on veut, on remonte quand on peut. Le maître battu, le lieu reste vide quelques jours ; ressorti avant, il
/// se remplit presque aussitôt : dormir et revenir, c'est tout recommencer (demande de l'auteur du 31/12/2026).
/// </summary>
public static class Dungeons
{
    /// <summary>Jours avant que d'autres s'installent dans un donjon vidé.</summary>
    public const double ReturnDays = 3;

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

    /// <summary>Part de journée avant que les salles d'un donjon entamé se remplissent : le temps d'une sieste.</summary>
    public const double RegroupDays = 0.2;

    /// <summary>Le héros ressort. Sans leur maître, les autres s'en vont ; sinon, ils reprendront leurs salles.</summary>
    public static DungeonState Leave(DungeonState state, int rooms, double now)
        => state.EmptyAt is not null ? state
            : state.IsCleared(rooms - 1) ? state with { Rooms = (1 << rooms) - 1, EmptyAt = now, Population = 0, LeftAt = null }
            : state with { LeftAt = now };

    /// <summary>Ce qu'on avait commencé à vider est de nouveau plein, gardiens des recoins compris. Ce qu'on a pris reste pris.</summary>
    public static DungeonState Regroup(DungeonState state, int normal, double now, double dayLength)
        => state.EmptyAt is null && state.LeftAt is { } left && now >= left + (RegroupDays * dayLength)
            ? state with { Rooms = 0, Sides = state.Sides & 255, LeftAt = null, Population = Math.Max(state.Population, normal) } : state;

    /// <summary>Une fois sur tant, on n'est pas seul près du feu.</summary>
    public const int RestDanger = 4;

    /// <summary>Chances sur cent qu'un coffre de côté cache une pièce rare.</summary>
    public const int RareChance = 50;

    /// <summary>
    /// Les passages de côté d'un donjon. Leur place ne change pas ; ce qu'on y trouve, si, à chaque fois que d'autres s'y
    /// installent. Il y a toujours un coffre gardé, jamais deux fois la même chose dans une descente, et au moins une seconde
    /// route : on ne traverse pas un donjon en ligne droite (demande de l'auteur du 30/12/2026).
    /// </summary>
    /// <param name="seed">Graine du monde.</param>
    /// <param name="rooms">Salles du donjon.</param>
    /// <param name="state">Où il en est : un recoin sans gardien le reste.</param>
    /// <param name="crowd">Occupants d'une salle ordinaire : là où chacun compte pour deux, un seul garde le coffre.</param>
    /// <param name="secret">La seconde route cache toujours la fissure vers l'antre : c'est ce qui rend la trappe accessible à qui ne peut pas battre le maître.</param>
    public static List<DenSide> Sides(int seed, int rooms, DungeonState state, int crowd = 2, bool secret = false)
    {
        // Une seconde route prend deux couloirs : celui qui l'ouvre et le suivant, où elle revient.
        (int Before, bool Loop)[] forks = rooms switch
        {
            < 3 => Array.Empty<(int, bool)>(),
            3 => new[] { (0, false), (1, true) },
            4 => new[] { (1, false), (2, true) },
            5 => new[] { (1, false), (2, true), (4, false) },
            _ => new[] { (1, true), (3, false), (4, true) },
        };
        SeededRandom random = Draw.For(seed, "sides-" + state.Id, state.Times);
        int cache = forks.Length == 0 ? 0 : random.Next(0, forks.Length);
        int hidden = secret ? Array.FindIndex(forks, f => f.Loop) : -1;
        cache = cache == hidden && hidden >= 0 ? (hidden + 1) % forks.Length : cache;
        var left = new List<DenSideKind> { DenSideKind.Wounded, DenSideKind.Rest };
        if (!secret)
        {
            left.Add(DenSideKind.Crawl);
        }

        var sides = new List<DenSide>();
        for (int i = 0; i < forks.Length; i++)
        {
            (int before, bool loop) = forks[i];
            // Une fissure juste devant l'antre n'épargnerait rien.
            List<DenSideKind> fit = left.Where(k => k != DenSideKind.Crawl || before < rooms - 1).ToList();
            DenSideKind kind = i == cache ? DenSideKind.Cache : i == hidden ? DenSideKind.Crawl : fit[random.Next(0, fit.Count)];
            left.Remove(kind);
            // Un trésor et un passage se gardent ; un blessé et un feu, non : c'est la route tranquille, pour qui la trouve.
            bool guarded = kind == DenSideKind.Cache || (loop && kind == DenSideKind.Crawl);
            sides.Add(new DenSide(before, kind, guarded && !state.IsUnguarded(i) ? Math.Clamp(crowd, 1, 2) : 0, loop));
        }

        return sides;
    }

    /// <summary>Le coffre d'un recoin, en cuivre : mieux que rien, moins que celui du fond.</summary>
    public static int Cache(int level) => 20 + (8 * level);

    public static int Hardening(int times) => Math.Clamp(times, 0, MaxHardening);

    /// <summary>Le coffre du fond, en cuivre.</summary>
    public static int Hoard(int level, int times) => (int)Math.Round((30 + (14 * level)) * (times == 0 ? 1 : 0.5));
}
