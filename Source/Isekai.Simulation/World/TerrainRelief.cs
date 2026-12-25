using System;
using System.Collections.Generic;
using System.Numerics;
using Isekai.Simulation.Hex;

namespace Isekai.Simulation.World;

/// <summary>Le sol en un point : hauteur (m) et part de chaque milieu (0 à 1).</summary>
/// <param name="Height">Hauteur du sol, en mètres (0 = niveau de référence).</param>
/// <param name="Water">Part d'eau alentour (au-delà de 0,5 : sous l'eau).</param>
/// <param name="Forest">Part de forêt.</param>
/// <param name="Rock">Part de terrain rocheux.</param>
/// <param name="Hill">Part de colline.</param>
/// <param name="Road">Présence d'un chemin de terre.</param>
public readonly record struct GroundSample(float Height, float Water, float Forest, float Rock, float Hill, float Road);

/// <summary>Un endroit où poser quelque chose.</summary>
/// <param name="Point">Où.</param>
/// <param name="Height">Hauteur à laquelle le poser : le point le plus bas sous l'objet, pour qu'aucun bord ne flotte.</param>
/// <param name="Drop">Dénivelé sous l'objet, en mètres.</param>
/// <param name="IsDry">Rien ne dépasse sur l'eau ni sur une berge.</param>
public readonly record struct Footing(Vector2 Point, float Height, float Drop, bool IsDry)
{
    /// <summary>Dénivelé qu'un objet supporte sans avoir l'air de tomber.</summary>
    public const float MaxDrop = 0.8f;

    public bool IsSound => IsDry && Drop <= MaxDrop;
}

/// <summary>
/// Relief continu du monde (notes de conception §5) : l'exploration montre un paysage d'un seul
/// tenant, sans dalles. Les dalles restent la donnée (terrain, monstres, brouillard, sauvegarde) ;
/// ici, on les fond les unes dans les autres.
/// </summary>
/// <remarks>
/// <para>
/// En chaque point, les milieux des dalles proches sont mélangés selon leur distance, puis un bruit
/// ajoute de légères ondulations. C'est une fonction pure de la position : deux morceaux de monde
/// voisins se raccordent sans couture, et le sol redevient le même après un rechargement.
/// </para>
/// <para>
/// Les bords sont déformés par un bruit d'environ un mètre, pour qu'on ne devine pas les hexagones.
/// </para>
/// </remarks>
public sealed class TerrainRelief
{
    /// <summary>Niveau de la surface de l'eau.</summary>
    public const float WaterLevel = -0.55f;

    private const float WaterDepth = 2.4f;
    private const float HillHeight = 3.4f;
    private const float RoadHalfWidth = 1.5f;

    private readonly Func<HexCoord, HexCell> _cellAt;
    private readonly HexLayout _layout;
    private readonly int _seed;
    private readonly IReadOnlyList<(Vector2 From, Vector2 To)> _roads;
    private readonly IReadOnlyList<Clearing> _clearings;

    /// <param name="cellAt">Contenu d'une dalle, chargée ou non.</param>
    /// <param name="layout">Disposition des dalles.</param>
    /// <param name="seed">Graine du monde.</param>
    /// <param name="roads">Tronçons de chemin (points du plan).</param>
    /// <param name="clearings">Terrains aplanis (villages).</param>
    public TerrainRelief(Func<HexCoord, HexCell> cellAt, HexLayout layout, int seed, IReadOnlyList<(Vector2 From, Vector2 To)>? roads = null, IReadOnlyList<Clearing>? clearings = null)
    {
        _cellAt = cellAt;
        _layout = layout;
        _seed = seed;
        _roads = roads ?? Array.Empty<(Vector2, Vector2)>();
        _clearings = clearings ?? Array.Empty<Clearing>();
    }

    /// <summary>Le point est-il sur un terrain aplani, ou assez près pour en gêner l'entrée ?</summary>
    public bool IsCleared(Vector2 point)
    {
        foreach (Clearing clearing in _clearings)
        {
            if (clearing.Weight(point) > 0f)
            {
                return true;
            }
        }

        return false;
    }

    public float HeightAt(Vector2 point) => Sample(point).Height;

    public GroundSample Sample(Vector2 point)
    {
        // Déformation douce du plan avant de regarder les dalles : les lisières ondulent.
        var warped = point + new Vector2(Wave(point, 5f, 11), Wave(point, 5f, 12)) * 1.3f;
        HexCoord home = _layout.WorldToHex(warped);

        // Au-delà de ce rayon, une dalle ne pèse plus rien. Il reste sous la distance d'une dalle de
        // la deuxième couronne : regarder les six voisines suffit, sans saut d'une dalle à l'autre.
        float reach = _layout.TileWidth * 1.1f;
        float total = 0f, water = 0f, forest = 0f, rock = 0f, hill = 0f;
        for (int i = -1; i < 6; i++)
        {
            HexCoord cell = i < 0 ? home : home.Neighbor((HexDirection)i);
            float near = 1f - Vector2.DistanceSquared(warped, _layout.HexToWorld(cell)) / (reach * reach);
            if (near <= 0f)
            {
                continue;
            }

            float weight = near * near * near;
            total += weight;
            HexCell content = _cellAt(cell);
            water += content.Terrain == HexTerrain.Water ? weight : 0f;
            forest += content.Feature == HexFeature.Trees ? weight : 0f;
            rock += content.Feature == HexFeature.Rock ? weight : 0f;
            hill += content.Feature == HexFeature.Hill ? weight : 0f;
        }

        water /= total;
        forest /= total;
        rock /= total;
        hill /= total;

        float road = water > 0.2f ? 0f : Road(point);
        float bumps = Wave(point, 17f, 21) * 0.55f + Wave(point, 6f, 22) * 0.16f;
        // Le chemin est tassé par les passages, les rochers affleurent, les berges descendent.
        float land = bumps * (1f - 0.6f * road) + rock * 0.35f + SmoothStep(0.15f, 0.95f, hill) * HillHeight - road * 0.06f;
        float height = land * (1f - SmoothStep(0.1f, 0.5f, water)) - SmoothStep(0.22f, 0.8f, water) * WaterDepth;
        var ground = new GroundSample(height, water, forest, rock, hill, road);
        foreach (Clearing clearing in _clearings)
        {
            float flat = clearing.Weight(point);
            if (flat > 0f)
            {
                float wild = 1f - flat;
                ground = new GroundSample(height * wild, water * wild, forest * wild, rock * wild, hill * wild, road * wild + clearing.Worn(point) * flat);
            }
        }

        return ground;
    }

    /// <summary>
    /// Le meilleur endroit où poser un objet près d'un point : au sec, à plat, puis au plus près. Le sol est jugé sous
    /// toute l'emprise de l'objet, pas seulement en son centre : c'est ce qui le ferait dépasser d'une berge.
    /// </summary>
    /// <param name="wanted">Où l'on voudrait le poser.</param>
    /// <param name="footprint">Rayon de l'objet au sol, en mètres.</param>
    /// <param name="reach">Jusqu'où on peut le décaler (0 : seulement juger cet endroit).</param>
    public Footing FindFooting(Vector2 wanted, float footprint, float reach)
    {
        Footing best = Judge(wanted, footprint);
        float bestScore = Score(best, wanted);
        for (int ring = 1; ring <= 3 && reach > 0f; ring++)
        {
            for (int i = 0; i < ring * 6; i++)
            {
                float angle = MathF.Tau * i / (ring * 6);
                Footing other = Judge(wanted + (new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * reach * ring / 3f), footprint);
                float score = Score(other, wanted);
                if (score < bestScore)
                {
                    (best, bestScore) = (other, score);
                }
            }
        }

        return best;

        // Un peu de pente vaut mieux qu'un grand détour ; l'eau, jamais.
        static float Score(Footing f, Vector2 from) => (f.IsDry ? 0f : 100f) + f.Drop + (Vector2.Distance(f.Point, from) * 0.03f);
    }

    private Footing Judge(Vector2 point, float footprint)
    {
        GroundSample center = Sample(point);
        float low = center.Height, high = center.Height, water = center.Water;
        // Deux couronnes : le bord, et à mi-chemin pour ne pas manquer un creux sous un grand objet.
        for (int i = 0; i < 12; i++)
        {
            float angle = MathF.Tau * i / 12f;
            GroundSample edge = Sample(point + (new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * footprint * (i % 3 == 0 ? 0.5f : 1f)));
            low = MathF.Min(low, edge.Height);
            high = MathF.Max(high, edge.Height);
            water = MathF.Max(water, edge.Water);
        }

        // La berge descend dès 0,1 d'eau alentour (voir Sample).
        return new Footing(point, low, high - low, water < 0.2f && low > WaterLevel + 0.15f);
    }

    /// <summary>Point du chemin réel (avec ses méandres) à la fraction <paramref name="t"/> d'un tronçon.</summary>
    public Vector2 RoadPoint(Vector2 from, Vector2 to, float t)
    {
        Vector2 wanted = Vector2.Lerp(from, to, t);
        Vector2 point = wanted;
        // On inverse la déformation de proche en proche : elle est douce, quelques passes suffisent.
        for (int i = 0; i < 12; i++)
        {
            point += (wanted - Winding(point)) * 0.6f;
        }

        return point;
    }

    // Le tracé serpente : on déforme le plan au lieu de courber chaque tronçon.
    private Vector2 Winding(Vector2 point) => point + new Vector2(Wave(point, 13f, 31), Wave(point, 13f, 32)) * 2.6f;

    private float Road(Vector2 point)
    {
        float nearest = float.MaxValue;
        Vector2 winding = Winding(point);
        foreach ((Vector2 from, Vector2 to) in _roads)
        {
            Vector2 along = to - from;
            float t = along.LengthSquared() < 1e-4f ? 0f : Math.Clamp(Vector2.Dot(winding - from, along) / along.LengthSquared(), 0f, 1f);
            nearest = MathF.Min(nearest, Vector2.Distance(winding, from + along * t));
        }

        return 1f - SmoothStep(RoadHalfWidth * 0.55f, RoadHalfWidth * 1.35f, nearest);
    }

    /// <summary>Bruit lissé entre −1 et 1, de période <paramref name="size"/> mètres.</summary>
    private float Wave(Vector2 point, float size, int channel)
        => (float)(ProceduralTerrain.Noise(point.X / size, point.Y / size, _seed ^ (channel * 7919)) * 2.0 - 1.0);

    private static float SmoothStep(float from, float to, float value)
    {
        float t = Math.Clamp((value - from) / (to - from), 0f, 1f);
        return t * t * (3f - 2f * t);
    }
}
