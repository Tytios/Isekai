using System;
using System.Numerics;

namespace Isekai.Simulation.Combat;

/// <summary>Où poser un repère au bord de l'écran pour ce qu'on ne voit pas (notes de conception §4).</summary>
public static class ScreenEdge
{
    /// <summary>Le repère et la direction de sa flèche, ou <c>null</c> si la cible se voit déjà.</summary>
    /// <param name="point">La cible, projetée à l'écran.</param>
    /// <param name="behind">Elle est derrière la caméra : sa projection est retournée.</param>
    /// <param name="screen">Taille de l'écran.</param>
    /// <param name="corner">Coin haut gauche du cadre où les repères peuvent se poser.</param>
    /// <param name="opposite">Son coin bas droit.</param>
    public static (Vector2 At, float Angle)? Mark(Vector2 point, bool behind, Vector2 screen, Vector2 corner, Vector2 opposite)
    {
        if (!behind && point.X >= 0f && point.Y >= 0f && point.X <= screen.X && point.Y <= screen.Y)
        {
            return null;
        }

        Vector2 center = (corner + opposite) / 2f;
        Vector2 way = behind ? center - point : point - center;
        if (way.LengthSquared() < 1e-4f)
        {
            way = Vector2.UnitY;
        }

        // Le premier bord que rencontre la direction arrête le repère.
        Vector2 half = (opposite - corner) / 2f;
        float reach = MathF.Min(way.X == 0f ? float.MaxValue : half.X / MathF.Abs(way.X), way.Y == 0f ? float.MaxValue : half.Y / MathF.Abs(way.Y));
        return (center + (way * reach), MathF.Atan2(way.Y, way.X));
    }
}
