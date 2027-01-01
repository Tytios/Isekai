using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Isekai.Simulation.Hex;

namespace Isekai.Simulation.World;

/// <summary>Une butte levée devant un lieu : de loin, elle le cache ; arrivé en haut ou à côté, on le découvre.</summary>
/// <param name="Center">Son sommet, dans le plan du monde.</param>
/// <param name="Radius">Rayon au pied, en mètres.</param>
/// <param name="Height">Hauteur ajoutée au relief, en mètres.</param>
public readonly record struct Mound(Vector2 Center, float Radius, float Height)
{
    /// <summary>Ce qu'elle ajoute au sol en ce point.</summary>
    public float At(Vector2 point)
    {
        float away = Vector2.DistanceSquared(point, Center);
        if (away >= Radius * Radius)
        {
            return 0f;
        }

        float t = 1f - (MathF.Sqrt(away) / Radius);
        return Height * t * t * (3f - (2f * t));
    }
}

/// <summary>
/// Les lieux du monde, disposés comme dans Zelda: Breath of the Wild (notes de conception §5.6, demande de l'auteur du
/// 01/01/2027) : un signe plus haut que les arbres attire de loin, une butte cache l'entrée jusqu'au dernier moment, et de
/// chaque lieu on en aperçoit un autre.
/// </summary>
public static class Wayside
{
    /// <summary>Lieux gardés pour chaque petit dieu dans le monde entier : au-delà, on ne les regardait plus.</summary>
    public const int PerGod = 3;

    public const float MoundRadius = 12f, MoundHeight = 5f;

    /// <summary>Entre un lieu et le sommet de sa butte, en mètres.</summary>
    private static readonly float[] Gaps = { 19f, 22f, 25f };

    /// <summary>Écarts essayés autour du chemin d'arrivée, en radians.</summary>
    private static readonly float[] Turns = { 0f, 0.3f, -0.3f, 0.6f, -0.6f };

    /// <summary>
    /// Trie les lieux d'une même sorte : d'abord le plus proche du départ, puis chaque fois le plus éloigné de ceux qu'on a
    /// gardés. Les autres places, déjà bonnes à bâtir, servent à autre chose.
    /// </summary>
    public static (IReadOnlyList<HexCoord> Kept, IReadOnlyList<HexCoord> Freed) Thin(IReadOnlyList<HexCoord> cells, int keep)
    {
        var left = cells.OrderBy(c => c.DistanceTo(HexCoord.Zero)).ThenBy(c => c.Q).ThenBy(c => c.R).ToList();
        var kept = new List<HexCoord>();
        while (kept.Count < keep && left.Count > 0)
        {
            HexCoord next = kept.Count == 0 ? left[0] : left.MaxBy(c => kept.Min(k => k.DistanceTo(c)));
            kept.Add(next);
            left.Remove(next);
        }

        return (kept, left);
    }

    /// <summary>
    /// Relie des passages deux par deux, chaque fois les deux plus éloignés : un raccourci qui fait gagner trois pas n'en est
    /// pas un. Un passage sans jumeau n'est pas creusé.
    /// </summary>
    public static IReadOnlyList<(HexCoord A, HexCoord B)> Pair(IReadOnlyList<HexCoord> cells, int shortest)
    {
        var left = cells.ToList();
        var pairs = new List<(HexCoord, HexCoord)>();
        while (left.Count > 1)
        {
            (HexCoord a, HexCoord b) = left.SelectMany((a, i) => left.Skip(i + 1).Select(b => (A: a, B: b)))
                .OrderByDescending(p => p.A.DistanceTo(p.B)).ThenBy(p => p.A.Q).ThenBy(p => p.A.R).First();
            if (a.DistanceTo(b) < shortest)
            {
                break;
            }

            pairs.Add((a, b));
            left.Remove(a);
            left.Remove(b);
        }

        return pairs;
    }

    /// <summary>Où lever la butte d'un lieu, du côté où l'on arrive.</summary>
    /// <param name="place">Le lieu.</param>
    /// <param name="arrival">D'où l'on vient.</param>
    /// <param name="isFree">Rien ne gêne une butte de ce centre ?</param>
    /// <returns><c>null</c> s'il n'y a pas la place.</returns>
    public static Mound? Screen(Vector2 place, Vector2 arrival, Func<Vector2, bool> isFree)
    {
        Vector2 way = arrival - place;
        if (way.Length() < Gaps[^1])
        {
            return null;
        }

        float heading = MathF.Atan2(way.Y, way.X);
        foreach (float turn in Turns)
        {
            foreach (float gap in Gaps)
            {
                Vector2 top = place + (new Vector2(MathF.Cos(heading + turn), MathF.Sin(heading + turn)) * gap);
                if (isFree(top))
                {
                    return new Mound(top, MoundRadius, MoundHeight);
                }
            }
        }

        return null;
    }

    /// <summary>
    /// Voit-on un point depuis un autre ? On suit le rayon de l'œil à la cible et l'on regarde si le sol ou les arbres le coupent.
    /// </summary>
    /// <param name="from">L'œil, dans le plan du monde.</param>
    /// <param name="eye">Hauteur de l'œil.</param>
    /// <param name="to">La cible.</param>
    /// <param name="top">Hauteur de la cible.</param>
    /// <param name="cover">Hauteur de ce qui cache, en un point : sol, arbres, rochers.</param>
    /// <param name="bare">Mètres laissés libres aux deux bouts : ce qui touche l'œil ou le pied de la cible ne compte pas.</param>
    public static bool Sees(Vector2 from, float eye, Vector2 to, float top, Func<Vector2, float> cover, float bare = 6f)
    {
        float length = Vector2.Distance(from, to);
        for (float along = bare; along < length - bare; along += 4f)
        {
            float t = along / length;
            if (cover(Vector2.Lerp(from, to, t)) > eye + ((top - eye) * t))
            {
                return false;
            }
        }

        return true;
    }
}
