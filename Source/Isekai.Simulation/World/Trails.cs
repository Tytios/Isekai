using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;

namespace Isekai.Simulation.World;

/// <summary>Ce qu'on trouve au bout d'une piste.</summary>
public enum TrailKind
{
    /// <summary>Des empreintes, puis une cachette.</summary>
    Stash,

    /// <summary>Une terre piétinée, puis deux bandes qui se battent.</summary>
    Brawl,

    /// <summary>De la fumée au loin, et quelqu'un dessous.</summary>
    Smoke,

    /// <summary>Des affaires semées, puis leur propriétaire, bien embêté.</summary>
    Trouble,
}

/// <summary>Une piste en cours (sauvegardée telle quelle).</summary>
public sealed record Trail
{
    public TrailKind Kind { get; init; }

    /// <summary>Où elle mène.</summary>
    public int Q { get; init; }

    public int R { get; init; }

    /// <summary>Les signes, du premier au dernier : deux nombres par case.</summary>
    public List<int> Signs { get; init; } = new();

    /// <summary>La cachette d'un menteur : ses amis y attendent.</summary>
    public string? Ambush { get; init; }

    [System.Text.Json.Serialization.JsonIgnore]
    public HexCoord End => new(Q, R);

    public IEnumerable<HexCoord> SignCells()
    {
        for (int i = 0; i + 1 < Signs.Count; i += 2)
        {
            yield return new HexCoord(Signs[i], Signs[i + 1]);
        }
    }
}

/// <summary>Où en sont les pistes (sauvegardé tel quel).</summary>
public sealed record TrailLog
{
    /// <summary>Combien il y en a eu : sert de graine à la suivante.</summary>
    public int Count { get; init; }

    public TrailKind? Last { get; init; }

    public Trail? Open { get; init; }
}

/// <summary>
/// Des pistes à suivre quand il ne se passe rien depuis un moment (demande de l'auteur du 30/12/2026). On les voit ou on
/// passe à côté : rien ne les annonce, rien ne les compte.
/// </summary>
public static class Trails
{
    /// <summary>Secondes de marche sans rien rencontrer avant qu'une piste s'offre : ses journaux montraient des trous de cinq à huit minutes.</summary>
    public const double QuietSeconds = 140;

    public const int Nearest = 4;
    public const int Farthest = 7;

    /// <summary>Au-delà, la piste est froide : on l'a manquée.</summary>
    public const int Lost = 16;

    /// <summary>Trace la prochaine piste, plutôt dans la direction où va le héros. <c>null</c> : pas la place ici.</summary>
    /// <param name="log">Les pistes d'avant.</param>
    /// <param name="seed">Graine du monde.</param>
    /// <param name="hero">Dalle du héros.</param>
    /// <param name="heading">Par où il va (<c>null</c> : peu importe).</param>
    /// <param name="canEnd">Peut-on poser quelque chose sur cette dalle ?</param>
    /// <param name="canWalk">Peut-on laisser un signe sur cette dalle ?</param>
    public static Trail? Lay(TrailLog log, int seed, HexCoord hero, HexDirection? heading, Func<HexCoord, bool> canEnd, Func<HexCoord, bool> canWalk)
    {
        SeededRandom random = Draw.For(seed, "trail", log.Count);
        List<HexCoord> ends = HexCoord.Range(hero, Farthest).Where(c => c.DistanceTo(hero) >= Nearest && canEnd(c)).OrderBy(c => c.Q).ThenBy(c => c.R).ToList();
        if (heading is { } way)
        {
            HexCoord ahead = hero + (HexCoord.Direction(way) * Farthest);
            List<HexCoord> front = ends.Where(c => c.DistanceTo(ahead) < hero.DistanceTo(ahead)).ToList();
            ends = front.Count > 0 ? front : ends;
        }

        random.Shuffle(ends);
        foreach (HexCoord end in ends)
        {
            List<HexCoord> signs = HexCoord.Line(hero, end).Skip(1).SkipLast(1).Where(canWalk).ToList();
            if (signs.Count >= Nearest - 2)
            {
                TrailKind[] kinds = Enum.GetValues<TrailKind>().Where(k => k != log.Last).ToArray();
                return Toward(kinds[random.Next(0, kinds.Length)], end, signs);
            }
        }

        return null;
    }

    public static Trail Toward(TrailKind kind, HexCoord end, IEnumerable<HexCoord> signs)
        => new() { Kind = kind, Q = end.Q, R = end.R, Signs = signs.SelectMany(s => new[] { s.Q, s.R }).ToList() };
}
