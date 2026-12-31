using System;
using System.Collections.Generic;
using System.Numerics;
using Isekai.Simulation.Town;

namespace Isekai.Simulation.World;

/// <summary>Un tronçon de chemin, d'un lieu à l'autre : une sente, un vieux chemin à demi effacé, ou une route qui finit pavée.</summary>
/// <param name="From">D'où il part.</param>
/// <param name="To">Où il mène.</param>
/// <param name="HalfWidth">Demi-largeur, en mètres.</param>
/// <param name="Wear">1 : bien tracé ; plus bas, l'herbe le reprend par endroits.</param>
/// <param name="Paved">Il est pavé à moins de cette distance de son arrivée, en mètres (0 : jamais).</param>
/// <param name="Skip">Premiers mètres qu'on ne voit pas : un détour les remplace (derrière un village, à travers une halle).</param>
/// <param name="IsDetail">Un raccord : il se voit et se suit, mais ne déplace rien de ce qui était déjà bâti, et n'est pas sur la carte.</param>
public readonly record struct RoadTrack(Vector2 From, Vector2 To, float HalfWidth = 1.5f, float Wear = 1f, float Paved = 0f, float Skip = 0f, bool IsDetail = false)
{
    /// <summary>Demi-largeur de la chaussée pavée.</summary>
    public const float PavedHalfWidth = 2.7f;

    /// <summary>Sur combien de mètres le pavé prend la place de la terre.</summary>
    public const float PavingFade = 45f;

    /// <summary>On ne bâtit rien à moins de cette distance de son milieu.</summary>
    internal const float Reserve = 1.86f;

    public static implicit operator RoadTrack((Vector2 From, Vector2 To) ends) => new(ends.From, ends.To);

    public void Deconstruct(out Vector2 from, out Vector2 to) => (from, to) = (From, To);

    /// <summary>Le point du tronçon (droit, sans méandres) le plus proche.</summary>
    public Vector2 Nearest(Vector2 point, out float t)
    {
        Vector2 along = To - From;
        t = along.LengthSquared() < 1e-4f ? 0f : Math.Clamp(Vector2.Dot(point - From, along) / along.LengthSquared(), 0f, 1f);
        return From + (along * t);
    }

    /// <summary>Le point visible du tronçon le plus proche : comme <see cref="Nearest"/>, sans ses premiers mètres.</summary>
    public Vector2 NearestSeen(Vector2 point, out float t)
    {
        Vector2 nearest = Nearest(point, out t);
        if (Skip <= 0f)
        {
            return nearest;
        }

        float from = Math.Min(1f, Skip / Math.Max(0.01f, Vector2.Distance(From, To)));
        if (t >= from)
        {
            return nearest;
        }

        t = from;
        return Vector2.Lerp(From, To, t);
    }

    /// <summary>À quel point il est pavé à la fraction <paramref name="t"/> du trajet : quelques pierres d'abord, puis toute la chaussée.</summary>
    public float PavedAt(float t) => Paved <= 0f ? 0f : Math.Clamp((Paved - ((1f - t) * Vector2.Distance(From, To))) / PavingFade, 0f, 1f);

    /// <summary>
    /// Les pavés de la chaussée, rang par rang, du premier au plus proche de l'arrivée. Les premiers sont épars : la ville
    /// s'annonce de loin.
    /// </summary>
    /// <param name="relief">Le terrain, pour suivre les méandres du chemin.</param>
    /// <param name="size">Largeur et profondeur d'un pavé.</param>
    /// <param name="seed">Même graine, mêmes pierres.</param>
    /// <param name="isOver">Vrai dès que la rue du village prend le relais.</param>
    public IReadOnlyList<Paver> Pave(TerrainRelief relief, Vector2 size, int seed, Func<Vector2, bool> isOver)
    {
        var random = new Random(seed);
        float Jitter(float amount) => ((float)random.NextDouble() - 0.5f) * 2f * amount;
        var pavers = new List<Paver>();
        float length = Vector2.Distance(From, To);
        Vector2 last = relief.RoadPoint(From, To, Math.Max(0f, 1f - ((Paved + size.Y) / length)));
        int row = 0;
        for (float left = Paved; left > 0f; left -= size.Y, row++)
        {
            float t = 1f - (left / length);
            Vector2 middle = relief.RoadPoint(From, To, t);
            Vector2 along = middle - last;
            last = middle;
            if (along.LengthSquared() < 1e-6f)
            {
                continue;
            }

            if (isOver(middle))
            {
                break;
            }

            along = Vector2.Normalize(along);
            var across = new Vector2(-along.Y, along.X);
            float paved = PavedAt(t);
            for (float x = -PavedHalfWidth + (row % 2 == 0 ? 0f : size.X / 2f); x <= PavedHalfWidth; x += size.X)
            {
                // Au bord, un pavé sur trois manque ; au début de la chaussée, presque tous.
                double missing = 1f - ((MathF.Abs(x) > PavedHalfWidth - 0.7f ? 0.67f : 0.96f) * paved);
                Vector2 at = middle + (across * x);
                if (random.NextDouble() >= missing && relief.Sample(at).Water < 0.1f)
                {
                    pavers.Add(new Paver(at + new Vector2(Jitter(0.04f), Jitter(0.04f)), MathF.Atan2(across.Y, across.X) + Jitter(0.05f), size * (0.95f + Jitter(0.04f))));
                }
            }
        }

        return pavers;
    }
}
