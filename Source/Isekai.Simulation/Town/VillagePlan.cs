using System;
using System.Collections.Generic;
using System.Numerics;

namespace Isekai.Simulation.Town;

/// <summary>Un pavé posé : centre, orientation (radians) et dimensions, dans le plan du village.</summary>
public readonly record struct Paver(Vector2 Position, float Angle, Vector2 Size);

/// <summary>Le tracé d'un village.</summary>
public enum VillageLayout
{
    Crossroads,
    Mine,
}

/// <summary>
/// Voirie d'un village (§11.1) : une allée pavée qui monte du porche vers la place, une place ronde
/// autour du puits, et des sentes de terre vers les portes et les ruelles.
/// </summary>
/// <remarks>
/// Repère du village : le porche est vers +Y, l'auberge vers −Y. Les bâtiments de la scène
/// (<c>Scenes/Town/Hamlet.tscn</c>) bordent cette voirie sans jamais empiéter dessus.
/// </remarks>
public sealed class VillagePlan
{
    /// <summary>Rayon du terrain aplani sous le village.</summary>
    public const float Radius = 28f;

    public const float AvenueHalfWidth = 3.3f;
    public const float AvenueEnd = 28f;
    public const float SquareRadius = 8f;

    public static readonly Vector2 SquareCenter = new(0f, -6f);

    /// <summary>Le hameau de la Croisée : une allée pavée, des sentes vers les portes et l'arrière-cour.</summary>
    private static readonly VillagePlan Crossroads = new(paved: true, new (Vector2, Vector2, float)[]
    {
        (new(0f, 13.8f), new(-19f, 13f), 1.0f),
        (new(0f, 13.7f), new(20f, 12f), 1.0f),
        (new(-6f, -4f), new(-19f, -1f), 1.1f),
        (new(6f, -3f), new(18f, 0f), 1.1f),
        (new(-4f, -11f), new(-9f, -15f), 1.6f),
        (new(5f, -8f), new(11f, -9f), 1.6f),
        (new(5f, -9f), new(11.6f, -14.6f), 1.5f),
        (new(-5f, -8f), new(-11f, -8f), 2.2f),
    });

    /// <summary>Le village de la mine : rien de pavé, de la terre battue, et la voie des wagonnets jusqu'à la galerie.</summary>
    private static readonly VillagePlan Mine = new(paved: false, new (Vector2, Vector2, float)[]
    {
        (new(3f, -9f), new(9.5f, -18f), 3.4f),
        (new(-5f, -8f), new(-13f, -12f), 2.4f),
        (new(-4f, 3f), new(-13f, 4f), 2.0f),
        (new(4f, 2f), new(13f, 1f), 2.6f),
        (new(-3f, 13f), new(-14f, 15f), 1.4f),
        (new(3f, 13f), new(14f, 14f), 1.4f),
    });

    private readonly (Vector2 From, Vector2 To, float Width)[] _paths;

    private VillagePlan(bool paved, (Vector2 From, Vector2 To, float Width)[] paths)
    {
        IsPaved = paved;
        _paths = paths;
    }

    /// <summary>Allée et place pavées, ou seulement de la terre battue ?</summary>
    public bool IsPaved { get; }

    public static VillagePlan Of(VillageLayout layout) => layout == VillageLayout.Mine ? Mine : Crossroads;

    /// <summary>Distance au bord de la voirie pavée (négative dessus).</summary>
    public static float PavedDistance(Vector2 at)
    {
        float square = Vector2.Distance(at, SquareCenter) - SquareRadius;
        float avenue = MathF.Max(MathF.Abs(at.X) - AvenueHalfWidth, MathF.Max(SquareCenter.Y - at.Y, at.Y - AvenueEnd));
        return MathF.Min(square, avenue);
    }

    /// <summary>Usure du sol : 1 sous les pavés et sur les sentes, 0 dans l'herbe.</summary>
    public float Worn(Vector2 at)
    {
        float worn = Fade(PavedDistance(at), 0.2f, 1.6f);
        foreach ((Vector2 from, Vector2 to, float width) in _paths)
        {
            Vector2 along = to - from;
            float t = Math.Clamp(Vector2.Dot(at - from, along) / along.LengthSquared(), 0f, 1f);
            worn = MathF.Max(worn, Fade(Vector2.Distance(at, from + along * t), width * 0.5f, width * 1.5f));
        }

        return worn;
    }

    /// <summary>
    /// Pose les pavés : rangs en quinconce sur l'allée, cercles autour du puits sur la place. Les
    /// bords s'effritent et quelques pavés manquent.
    /// </summary>
    public static IReadOnlyList<Paver> Pave(int seed)
    {
        var random = new Random(seed);
        float Jitter(float amount) => ((float)random.NextDouble() - 0.5f) * 2f * amount;
        var pavers = new List<Paver>();
        void Lay(Vector2 at, float angle, Vector2 size)
        {
            // Au bord de l'herbe, un pavé sur trois manque ; ailleurs, un sur trente.
            double missing = PavedDistance(at) > -0.7f ? 0.33 : 0.033;
            if (random.NextDouble() >= missing)
            {
                pavers.Add(new Paver(at + new Vector2(Jitter(0.03f), Jitter(0.03f)), angle + Jitter(0.035f), size * (0.95f + Jitter(0.035f))));
            }
        }

        const float depth = 0.52f, width = 0.76f;
        for (int row = 0; ; row++)
        {
            float y = SquareCenter.Y + row * depth;
            if (y > AvenueEnd)
            {
                break;
            }

            float shift = row % 2 == 0 ? 0f : width / 2f;
            for (float x = -AvenueHalfWidth + shift; x <= AvenueHalfWidth; x += width)
            {
                var at = new Vector2(x, y);
                if (Vector2.Distance(at, SquareCenter) > SquareRadius + 0.35f)
                {
                    Lay(at, 0f, new Vector2(width, depth));
                }
            }
        }

        for (float radius = 1.75f; radius <= SquareRadius; radius += depth)
        {
            int count = (int)MathF.Round(MathF.Tau * radius / width);
            float start = (float)random.NextDouble();
            for (int i = 0; i < count; i++)
            {
                float angle = MathF.Tau * (i + start) / count;
                var outward = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
                Lay(SquareCenter + outward * radius, angle + MathF.PI / 2f, new Vector2(MathF.Tau * radius / count, depth));
            }
        }

        return pavers;
    }

    private static float Fade(float distance, float from, float to)
    {
        float t = Math.Clamp((distance - from) / (to - from), 0f, 1f);
        return 1f - t * t * (3f - 2f * t);
    }
}
