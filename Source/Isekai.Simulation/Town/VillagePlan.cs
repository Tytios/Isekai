using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Isekai.Simulation.Town;

/// <summary>Un pavé posé : centre, orientation (radians) et dimensions, dans le plan du village.</summary>
public readonly record struct Paver(Vector2 Position, float Angle, Vector2 Size);

/// <summary>Le tracé d'un village.</summary>
public enum VillageLayout
{
    Crossroads,
    Mine,
    Capital,

    /// <summary>Un village à relever, en terre battue.</summary>
    Clearing,

    /// <summary>Un village à relever : une place pavée, une allée de terre.</summary>
    Orchard,

    /// <summary>Un village à relever, tout en pierre.</summary>
    Heights,
}

/// <summary>Une rue pavée : son axe, et sa demi-largeur.</summary>
public readonly record struct Street(Vector2 From, Vector2 To, float HalfWidth);

/// <summary>Une place ronde pavée, et ce qu'on laisse libre au milieu (puits, fontaine).</summary>
public readonly record struct Plaza(Vector2 Center, float Radius, float Heart = 1.75f);

/// <summary>
/// Voirie d'un lieu habité (§11.1) : rues et places pavées, sentes de terre vers les portes et les ruelles.
/// </summary>
/// <remarks>
/// Repère du lieu : l'entrée est vers +Y. Les bâtiments de la scène (<c>Scenes/Town/</c>) bordent cette voirie sans
/// jamais empiéter dessus.
/// </remarks>
public sealed class VillagePlan
{
    /// <summary>Le hameau de la Croisée : une allée pavée, des sentes vers les portes et l'arrière-cour.</summary>
    private static readonly VillagePlan Crossroads = new()
    {
        Radius = 29f, // le sanctuaire occupe le coin du nord-ouest, un peu au-delà du cercle habituel
        Streets = new Street[] { new(new(0f, 28f), new(0f, -6f), 3.3f) },
        Plazas = new Plaza[] { new(new(0f, -6f), 8f) },
        Paths = new (Vector2, Vector2, float)[]
        {
            (new(0f, 13.8f), new(-19f, 13f), 1.0f),
            (new(0f, 13.7f), new(20f, 12f), 1.0f),
            (new(-6f, -4f), new(-19f, -1f), 1.1f),
            (new(6f, -3f), new(18f, 0f), 1.1f),
            (new(-4f, -11f), new(-10.4f, -17f), 1.6f),
            (new(5f, -8f), new(11f, -9f), 1.6f),
            (new(5f, -9f), new(11.6f, -14.6f), 1.5f),
            (new(-5f, -8f), new(-11f, -8f), 2.2f),
        },
    };

    /// <summary>Le village de la mine : rien de pavé, de la terre battue, et la voie des wagonnets jusqu'à la galerie.</summary>
    private static readonly VillagePlan Mine = new()
    {
        IsPaved = false,
        Streets = Crossroads.Streets,
        Plazas = Crossroads.Plazas,
        Paths = new (Vector2, Vector2, float)[]
        {
            (new(3f, -9f), new(9.5f, -18f), 3.4f),
            (new(-5f, -8f), new(-13f, -12f), 2.4f),
            (new(-4f, 3f), new(-13f, 4f), 2.0f),
            (new(4f, 2f), new(13f, 1f), 2.6f),
            (new(-3f, 13f), new(-14f, 15f), 1.4f),
            (new(3f, 13f), new(14f, 14f), 1.4f),
        },
    };

    /// <summary>Les sentes des villages à relever : une par emplacement de <c>Tools/generer_villages_morts.py</c>.</summary>
    private static readonly (Vector2, Vector2, float)[] RevivalPaths =
    {
        (new(-3f, 14f), new(-8.5f, 14f), 1.8f),
        (new(3f, 14f), new(8.5f, 14f), 1.8f),
        (new(-3f, 2f), new(-11f, 1f), 1.8f),
        (new(3f, 2f), new(10.5f, 1f), 1.8f),
        (new(-6f, -9f), new(-11f, -12f), 1.8f),
        (new(6f, -9f), new(11f, -12f), 1.8f),
        (new(0f, -12f), new(0f, -16.5f), 3.2f),
        (new(-8.5f, 14f), new(-18f, 21.5f), 1f),
        (new(8.5f, 14f), new(18f, 21.5f), 1f),
        (new(-5f, -13f), new(-13f, -19f), 1f),
        (new(5f, -13f), new(11.5f, -19f), 1f),
    };

    private static readonly VillagePlan Clearing = new()
    {
        IsPaved = false,
        Streets = new Street[] { new(new(0f, 28f), new(0f, -6f), 2.6f) },
        Plazas = new Plaza[] { new(new(0f, -6f), 7.4f) },
        Paths = RevivalPaths,
    };

    private static readonly VillagePlan Orchard = new()
    {
        Plazas = new Plaza[] { new(new(0f, -6f), 7.4f) },
        Paths = RevivalPaths.Append((new(0f, 28f), new(0f, 0f), 4.4f)).ToArray(),
    };

    private static readonly VillagePlan Heights = new()
    {
        PaverSize = new(1.05f, 0.7f),
        Streets = new Street[] { new(new(0f, 28f), new(0f, -6f), 2.6f), new(new(-11f, 1f), new(11f, 1f), 1.6f) },
        Plazas = new Plaza[] { new(new(0f, -6f), 7.8f) },
        Paths = RevivalPaths,
    };

    /// <summary>
    /// La capitale (demande de l'auteur du 25/12/2026) : dix fois le hameau, close de murs. Une avenue va de la porte à
    /// la grand-place, puis au château ; à l'ouest les quartiers d'habitation, à l'est les forges et les entrepôts.
    /// </summary>
    /// <remarks>Tools/generer_capitale.py bâtit la ville sur ce même tracé ; une sonde vérifie qu'aucun mur n'y empiète.</remarks>
    private static readonly VillagePlan Capital = new()
    {
        Radius = 92f,
        Edge = 90f,
        IsRound = true,
        WalkCell = 0.5f,
        PaverSize = new(1.15f, 0.8f),
        BareRadius = 82f,
        Streets = new Street[]
        {
            new(new(0f, 92f), new(0f, 0f), 4.5f),
            new(new(0f, 0f), new(0f, -40f), 4f),
            new(new(-68f, 0f), new(68f, 0f), 3.2f),
            new(new(-30f, 58f), new(-30f, -44f), 2.5f),
            new(new(30f, 58f), new(30f, -44f), 2.5f),
            new(new(-54f, 40f), new(-54f, -40f), 2.2f),
            new(new(54f, 40f), new(54f, -40f), 2.5f),
            new(new(-54f, 32f), new(54f, 32f), 2.5f),
            new(new(-54f, -30f), new(-30f, -30f), 2.2f),
            new(new(30f, -30f), new(54f, -30f), 2.5f),
            new(new(-30f, 58f), new(30f, 58f), 2.2f),
        },
        Plazas = new Plaza[] { new(new(0f, 0f), 16f, 4.6f), new(new(0f, -38f), 9f, 0.4f) },
    };

    private VillagePlan()
    {
    }

    /// <summary>Rayon du terrain aplani sous le lieu.</summary>
    public float Radius { get; private init; } = 28f;

    /// <summary>Limite du lieu, depuis son centre : au-delà, on est de retour dans la nature.</summary>
    public float Edge { get; private init; } = 27f;

    /// <summary>La limite est un cercle (murailles), sinon un carré.</summary>
    public bool IsRound { get; private init; }

    /// <summary>Finesse de la grille de marche, en mètres : plus large dans une grande ville.</summary>
    public float WalkCell { get; private init; } = 0.3f;

    /// <summary>Allée et place pavées, ou seulement de la terre battue ?</summary>
    public bool IsPaved { get; private init; } = true;

    /// <summary>Taille d'un pavé (largeur, profondeur).</summary>
    public Vector2 PaverSize { get; private init; } = new(0.76f, 0.52f);

    /// <summary>Rayon où le sol est de terre tassée même entre les maisons (0 : de l'herbe).</summary>
    public float BareRadius { get; private init; }

    public IReadOnlyList<Street> Streets { get; private init; } = Array.Empty<Street>();

    public IReadOnlyList<Plaza> Plazas { get; private init; } = Array.Empty<Plaza>();

    private IReadOnlyList<(Vector2 From, Vector2 To, float Width)> Paths { get; init; } = Array.Empty<(Vector2, Vector2, float)>();

    public static VillagePlan Of(VillageLayout layout) => layout switch
    {
        VillageLayout.Mine => Mine,
        VillageLayout.Capital => Capital,
        VillageLayout.Clearing => Clearing,
        VillageLayout.Orchard => Orchard,
        VillageLayout.Heights => Heights,
        _ => Crossroads,
    };

    /// <summary>Le point est-il dans le lieu, à cette distance de sa limite ?</summary>
    public bool Holds(Vector2 at, float margin = 0f)
        => (IsRound ? at.Length() : MathF.Max(MathF.Abs(at.X), MathF.Abs(at.Y))) < Edge - margin;

    /// <summary>Distance au bord de la voirie pavée (négative dessus).</summary>
    public float PavedDistance(Vector2 at)
    {
        float nearest = float.MaxValue;
        foreach (Plaza plaza in Plazas)
        {
            nearest = MathF.Min(nearest, Vector2.Distance(at, plaza.Center) - plaza.Radius);
        }

        foreach (Street street in Streets)
        {
            nearest = MathF.Min(nearest, Off(street, at));
        }

        return nearest;
    }

    /// <summary>Usure du sol : 1 sous les pavés et sur les sentes, 0 dans l'herbe.</summary>
    public float Worn(Vector2 at)
    {
        float worn = Fade(PavedDistance(at), 0.2f, 1.6f);
        if (BareRadius > 0f)
        {
            worn = MathF.Max(worn, 0.55f * Fade(at.Length() - BareRadius, 0f, 4f));
        }

        foreach ((Vector2 from, Vector2 to, float width) in Paths)
        {
            Vector2 along = to - from;
            float t = Math.Clamp(Vector2.Dot(at - from, along) / along.LengthSquared(), 0f, 1f);
            worn = MathF.Max(worn, Fade(Vector2.Distance(at, from + along * t), width * 0.5f, width * 1.5f));
        }

        return worn;
    }

    /// <summary>
    /// Pose les pavés : cercles sur les places, rangs en quinconce le long des rues. Les bords s'effritent et quelques
    /// pavés manquent. Là où deux rues se croisent, la première tracée l'emporte.
    /// </summary>
    public IReadOnlyList<Paver> Pave(int seed)
    {
        var random = new Random(seed);
        float Jitter(float amount) => ((float)random.NextDouble() - 0.5f) * 2f * amount;
        var pavers = new List<Paver>();
        float width = PaverSize.X, depth = PaverSize.Y;
        void Lay(Vector2 at, float angle, Vector2 size)
        {
            // Au bord de l'herbe, un pavé sur trois manque ; ailleurs, un sur trente.
            double missing = PavedDistance(at) > -0.7f ? 0.33 : 0.033;
            if (random.NextDouble() >= missing)
            {
                pavers.Add(new Paver(at + new Vector2(Jitter(0.03f), Jitter(0.03f)), angle + Jitter(0.035f), size * (0.95f + Jitter(0.035f))));
            }
        }

        for (int s = 0; s < Streets.Count; s++)
        {
            Street street = Streets[s];
            Vector2 along = Vector2.Normalize(street.To - street.From);
            var across = new Vector2(-along.Y, along.X);
            float length = Vector2.Distance(street.From, street.To);
            float angle = MathF.Atan2(across.Y, across.X);
            for (int row = 0; row * depth <= length; row++)
            {
                float shift = row % 2 == 0 ? 0f : width / 2f;
                for (float x = -street.HalfWidth + shift; x <= street.HalfWidth; x += width)
                {
                    Vector2 at = street.From + (along * (row * depth)) + (across * x);
                    if (Plazas.All(p => Vector2.Distance(at, p.Center) > p.Radius + 0.35f) && Streets.Take(s).All(earlier => Off(earlier, at) > depth * 0.3f))
                    {
                        Lay(at, angle, new Vector2(width, depth));
                    }
                }
            }
        }

        foreach (Plaza plaza in Plazas)
        {
            for (float radius = plaza.Heart; radius <= plaza.Radius; radius += depth)
            {
                int count = Math.Max(3, (int)MathF.Round(MathF.Tau * radius / width));
                float start = (float)random.NextDouble();
                for (int i = 0; i < count; i++)
                {
                    float angle = MathF.Tau * (i + start) / count;
                    var outward = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
                    Lay(plaza.Center + outward * radius, angle + MathF.PI / 2f, new Vector2(MathF.Tau * radius / count, depth));
                }
            }
        }

        return pavers;
    }

    /// <summary>Distance au bord d'une rue aux bouts carrés (négative dessus).</summary>
    private static float Off(Street street, Vector2 at)
    {
        Vector2 way = street.To - street.From;
        float length = way.Length();
        way /= length;
        Vector2 from = at - street.From;
        float along = Vector2.Dot(from, way);
        float across = MathF.Abs((from.X * way.Y) - (from.Y * way.X));
        return MathF.Max(across - street.HalfWidth, MathF.Max(-along, along - length));
    }

    private static float Fade(float distance, float from, float to)
    {
        float t = Math.Clamp((distance - from) / (to - from), 0f, 1f);
        return 1f - t * t * (3f - 2f * t);
    }
}
