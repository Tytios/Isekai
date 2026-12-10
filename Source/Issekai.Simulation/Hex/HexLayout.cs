using System;
using System.Numerics;

namespace Issekai.Simulation.Hex;

/// <summary>
/// Conversion entre cases hexagonales et positions dans le monde, sur le plan horizontal.
/// </summary>
/// <remarks>
/// <para>
/// Le monde 3D de Godot utilise X (est) et Z (sud) pour le sol, Y pour la hauteur.
/// Ce code ne dépend pas de Godot : il travaille sur un <see cref="Vector2"/> où
/// <c>X</c> = X du monde et <c>Y</c> = Z du monde. La couche d'affichage fait la conversion.
/// </para>
/// <para>
/// Norme du projet (voir plan de production) : tuile « pointe en haut », de
/// <see cref="StandardTileWidth"/> mètres d'un côté plat à l'autre, centrée sur sa position.
/// </para>
/// </remarks>
public sealed class HexLayout
{
    /// <summary>Largeur standard d'une tuile, d'un côté plat à l'autre, en mètres.</summary>
    public const float StandardTileWidth = 2f;

    private static readonly float Sqrt3 = MathF.Sqrt(3f);

    /// <summary>Disposition standard du projet (tuiles de 2 m).</summary>
    public static readonly HexLayout Standard = new(StandardTileWidth);

    /// <param name="tileWidth">Largeur d'une tuile d'un côté plat à l'autre, en mètres.</param>
    public HexLayout(float tileWidth)
    {
        if (tileWidth <= 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(tileWidth), "La largeur doit être positive.");
        }

        TileWidth = tileWidth;
        // Pour un hexagone régulier, largeur plat-à-plat = √3 × rayon (centre → sommet).
        CircumRadius = tileWidth / Sqrt3;
    }

    /// <summary>Largeur d'une tuile d'un côté plat à l'autre.</summary>
    public float TileWidth { get; }

    /// <summary>Distance du centre à un sommet (aussi égale à la longueur d'un côté).</summary>
    public float CircumRadius { get; }

    /// <summary>Position du centre de la case dans le monde (X, Z).</summary>
    public Vector2 HexToWorld(HexCoord hex)
    {
        // Formules « pointy-top » : chaque pas en Q décale d'une largeur vers l'est ;
        // chaque pas en R décale d'une demi-largeur vers l'est et de 1,5 rayon vers le sud.
        float x = CircumRadius * (Sqrt3 * hex.Q + Sqrt3 / 2f * hex.R);
        float z = CircumRadius * (1.5f * hex.R);
        return new Vector2(x, z);
    }

    /// <summary>Case qui contient la position (X, Z) du monde.</summary>
    public HexCoord WorldToHex(Vector2 world)
    {
        // Inverse exact des formules de HexToWorld, puis arrondi à la case la plus proche.
        double q = (Sqrt3 / 3.0 * world.X - 1.0 / 3.0 * world.Y) / CircumRadius;
        double r = (2.0 / 3.0 * world.Y) / CircumRadius;
        return HexCoord.Round(q, r);
    }
}
