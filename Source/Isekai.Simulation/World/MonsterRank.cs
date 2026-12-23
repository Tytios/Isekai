using System;
using System.Collections.Generic;
using Isekai.Simulation.Town;

namespace Isekai.Simulation.World;

/// <summary>Rang de puissance d'une espèce, de la plus faible à la plus redoutable.</summary>
public enum MonsterRank
{
    E,
    D,
    C,
    B,
    A,
    S,
}

/// <summary>Ce que le rang d'un monstre veut dire pour la guilde : qui peut le chasser, et pour combien.</summary>
public static class MonsterRanks
{
    /// <summary>Rang d'une créature selon son niveau (même échelle que les données du bestiaire).</summary>
    public static MonsterRank OfLevel(int level) => level switch
    {
        <= 3 => MonsterRank.E,
        <= 7 => MonsterRank.D,
        <= 12 => MonsterRank.C,
        <= 18 => MonsterRank.B,
        <= 28 => MonsterRank.A,
        _ => MonsterRank.S,
    };

    /// <summary>Rang d'aventurier demandé pour une chasse : la guilde confie les E aux débutants, les S à l'élite.</summary>
    public static AdventurerRank HunterFor(MonsterRank rank) => rank == MonsterRank.S ? AdventurerRank.S : (AdventurerRank)rank;

    /// <summary>
    /// Prime d'une seule tête, en cuivre. Elle grimpe d'un tiers à chaque niveau : quelques cuivres pour un
    /// gobelin, une poignée d'argent pour un rang B, de l'or pour un rang S.
    /// </summary>
    public static int Bounty(int level) => (int)MathF.Round(1.6f * MathF.Pow(1.34f, Math.Clamp(level, 1, 45)));
}

/// <summary>Ce que le héros sait d'une espèce : il l'a croisée, il en a tué tant.</summary>
public sealed class Bestiary
{
    /// <summary>Victimes nécessaires pour connaître ses habitudes et son butin.</summary>
    public const int KillsToKnow = 3;

    private readonly Dictionary<string, int> _kills = new(StringComparer.Ordinal);

    public Bestiary(IReadOnlyDictionary<string, int>? save = null)
    {
        foreach ((string id, int kills) in save ?? new Dictionary<string, int>())
        {
            _kills[id] = Math.Max(0, kills);
        }
    }

    public bool Met(string id) => _kills.ContainsKey(id);

    public int Kills(string id) => _kills.GetValueOrDefault(id);

    public bool Knows(string id) => Kills(id) >= KillsToKnow;

    /// <summary>Première rencontre ? (Vrai une seule fois par espèce.)</summary>
    public bool Meet(string id) => _kills.TryAdd(id, 0);

    public void RecordKill(string id) => _kills[id] = Kills(id) + 1;

    public Dictionary<string, int> Capture() => new(_kills);
}
