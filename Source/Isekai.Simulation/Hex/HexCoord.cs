using System;
using System.Collections.Generic;

namespace Isekai.Simulation.Hex;

/// <summary>
/// Coordonnée d'une case hexagonale, en coordonnées <b>axiales</b> (Q, R).
/// </summary>
/// <remarks>
/// <para>
/// Pourquoi des coordonnées axiales : elles rendent les calculs (voisins, distance, zones)
/// simples et exacts, contrairement à un tableau 2D décalé (« offset ») où chaque formule dépend
/// de la parité de la ligne. On en dérive la troisième coordonnée « cubique » S = -Q - R,
/// car Q + R + S = 0 pour toute case.
/// </para>
/// <para>
/// Orientation retenue : hexagones « pointe en haut » (pointy-top). Q augmente vers l'est,
/// R augmente vers le sud-est. La conversion vers des positions dans le monde 3D est faite
/// par <see cref="HexLayout"/>.
/// </para>
/// Référence de travail : la page « Hexagonal Grids » de Red Blob Games (Amit Patel).
/// </remarks>
public readonly record struct HexCoord(int Q, int R)
{
    /// <summary>Troisième coordonnée cubique, toujours égale à -Q - R.</summary>
    public int S => -Q - R;

    /// <summary>La case d'origine (0, 0).</summary>
    public static readonly HexCoord Zero = new(0, 0);

    // Décalages vers les 6 voisins, dans l'ordre de l'énumération HexDirection.
    private static readonly HexCoord[] DirectionOffsets =
    {
        new(+1, 0),  // Est
        new(+1, -1), // Nord-Est
        new(0, -1),  // Nord-Ouest
        new(-1, 0),  // Ouest
        new(-1, +1), // Sud-Ouest
        new(0, +1),  // Sud-Est
    };

    public static HexCoord operator +(HexCoord a, HexCoord b) => new(a.Q + b.Q, a.R + b.R);

    public static HexCoord operator -(HexCoord a, HexCoord b) => new(a.Q - b.Q, a.R - b.R);

    public static HexCoord operator *(HexCoord a, int factor) => new(a.Q * factor, a.R * factor);

    /// <summary>Décalage d'une case dans la direction donnée.</summary>
    public static HexCoord Direction(HexDirection direction) => DirectionOffsets[(int)direction];

    /// <summary>Case voisine dans la direction donnée.</summary>
    public HexCoord Neighbor(HexDirection direction) => this + Direction(direction);

    /// <summary>Les 6 cases voisines, dans l'ordre de <see cref="HexDirection"/>.</summary>
    public IEnumerable<HexCoord> Neighbors()
    {
        foreach (HexCoord offset in DirectionOffsets)
        {
            yield return this + offset;
        }
    }

    /// <summary>Nombre de pas (déplacements d'une case) entre deux cases, sans obstacle.</summary>
    public static int Distance(HexCoord a, HexCoord b)
    {
        HexCoord d = a - b;
        // En coordonnées cubiques, la distance est la plus grande des trois différences absolues.
        return Math.Max(Math.Abs(d.Q), Math.Max(Math.Abs(d.R), Math.Abs(d.S)));
    }

    /// <summary>
    /// Direction de <paramref name="other"/> vue d'ici, lue sur un cadran : 0 à midi (le nord), puis 3 h, 6 h, 9 h.
    /// </summary>
    /// <remarks>
    /// Règle du jeu (demandée par l'auteur le 31/12/2026) : un coup qui doit choisir entre plusieurs ennemis les prend dans
    /// le sens des aiguilles d'une montre, midi d'abord. Le même calcul sert partout, donc on peut le prévoir.
    /// </remarks>
    public double ClockTo(HexCoord other)
    {
        HexCoord d = other - this;
        double east = d.Q + (d.R / 2.0), north = -d.R * Math.Sqrt(3) / 2;
        double angle = Math.Atan2(east, north);
        // Arrondi : deux ordinateurs doivent toujours trouver le même ordre.
        return Math.Round((angle < 0 ? angle + (2 * Math.PI) : angle) * 6 / Math.PI, 6) % 12;
    }

    /// <summary>Distance de cette case à <paramref name="other"/>.</summary>
    public int DistanceTo(HexCoord other) => Distance(this, other);

    /// <summary>
    /// Toutes les cases à une distance inférieure ou égale à <paramref name="radius"/> de
    /// <paramref name="center"/> (zone pleine, centre compris). Nombre de cases : 3r² + 3r + 1.
    /// </summary>
    public static IEnumerable<HexCoord> Range(HexCoord center, int radius)
    {
        if (radius < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(radius), "Le rayon doit être positif ou nul.");
        }

        for (int q = -radius; q <= radius; q++)
        {
            // Pour chaque colonne q, les valeurs de r possibles sont bornées pour rester dans
            // l'hexagone (contrainte |s| <= radius, avec s = -q - r).
            int rMin = Math.Max(-radius, -q - radius);
            int rMax = Math.Min(radius, -q + radius);
            for (int r = rMin; r <= rMax; r++)
            {
                yield return center + new HexCoord(q, r);
            }
        }
    }

    /// <summary>
    /// Les cases situées exactement à la distance <paramref name="radius"/> de
    /// <paramref name="center"/> (un anneau). Pour un rayon 0, renvoie le centre seul.
    /// </summary>
    /// <remarks>
    /// Utile pour les bords d'une carte de combat (cases de fuite) ou les attaques en anneau.
    /// Principe : on part d'un coin de l'anneau, puis on parcourt ses 6 côtés de
    /// <paramref name="radius"/> cases chacun.
    /// </remarks>
    public static IEnumerable<HexCoord> Ring(HexCoord center, int radius)
    {
        if (radius < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(radius), "Le rayon doit être positif ou nul.");
        }

        if (radius == 0)
        {
            yield return center;
            yield break;
        }

        HexCoord current = center + Direction(HexDirection.SouthWest) * radius;
        for (int side = 0; side < 6; side++)
        {
            for (int step = 0; step < radius; step++)
            {
                yield return current;
                current = current.Neighbor((HexDirection)side);
            }
        }
    }

    /// <summary>
    /// Arrondit une coordonnée fractionnaire (issue d'une position dans le monde) à la case
    /// qui la contient.
    /// </summary>
    /// <remarks>
    /// Arrondir Q et R séparément donne parfois une case voisine erronée près des bords.
    /// La méthode correcte arrondit les trois coordonnées cubiques, puis recalcule celle qui
    /// a subi la plus grande erreur d'arrondi à partir des deux autres (pour garder Q + R + S = 0).
    /// </remarks>
    public static HexCoord Round(double q, double r)
    {
        double s = -q - r;

        double roundedQ = Math.Round(q);
        double roundedR = Math.Round(r);
        double roundedS = Math.Round(s);

        double errorQ = Math.Abs(roundedQ - q);
        double errorR = Math.Abs(roundedR - r);
        double errorS = Math.Abs(roundedS - s);

        if (errorQ > errorR && errorQ > errorS)
        {
            roundedQ = -roundedR - roundedS;
        }
        else if (errorR > errorS)
        {
            roundedR = -roundedQ - roundedS;
        }

        return new HexCoord((int)roundedQ, (int)roundedR);
    }

    /// <summary>
    /// Cases traversées par un segment droit de <paramref name="a"/> à <paramref name="b"/>,
    /// extrémités comprises (sert à la ligne de vue).
    /// </summary>
    /// <remarks>
    /// On échantillonne le segment en N + 1 points (N = distance), et on arrondit chaque point à
    /// sa case. Un minuscule décalage évite les ambiguïtés quand le segment longe exactement
    /// l'arête entre deux cases : le résultat reste stable et identique dans les deux sens de calcul.
    /// </remarks>
    public static List<HexCoord> Line(HexCoord a, HexCoord b)
    {
        const double nudge = 1e-6;
        int distance = Distance(a, b);
        var cells = new List<HexCoord>(distance + 1);
        double aq = a.Q + nudge;
        double ar = a.R + nudge;
        double bq = b.Q + nudge;
        double br = b.R + nudge;

        for (int i = 0; i <= distance; i++)
        {
            double t = distance == 0 ? 0.0 : (double)i / distance;
            cells.Add(Round(aq + (bq - aq) * t, ar + (br - ar) * t));
        }

        return cells;
    }

    public override string ToString() => $"({Q}, {R})";
}
