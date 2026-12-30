using System;
using System.Numerics;

namespace Isekai.Simulation.World;

/// <summary>
/// Un terrain aplani au milieu du relief (village) : le sol y est à la hauteur 0, sans eau, sans
/// colline ni arbre, puis rejoint doucement la nature autour.
/// </summary>
/// <param name="Center">Centre, dans le plan du monde.</param>
/// <param name="Radius">Rayon entièrement plat, en mètres.</param>
/// <param name="Worn">Usure du sol en un point du monde (0 : herbe, 1 : terre nue).</param>
/// <param name="Holds">Le point est-il dans l'enceinte ? Au-dehors, les chemins restent visibles jusqu'à la porte (<c>null</c> : ils s'effacent dès le terrain plat).</param>
public sealed record Clearing(Vector2 Center, float Radius, Func<Vector2, float> Worn, Func<Vector2, bool>? Holds = null)
{
    /// <summary>Largeur du raccord avec le relief alentour.</summary>
    public const float Margin = 8f;

    /// <summary>Emprise en un point : 1 dedans, 0 au-delà du raccord.</summary>
    public float Weight(Vector2 point)
    {
        float t = Math.Clamp((Vector2.Distance(point, Center) - Radius) / Margin, 0f, 1f);
        return 1f - t * t * (3f - 2f * t);
    }
}
