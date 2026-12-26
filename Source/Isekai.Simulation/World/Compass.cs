using System;

namespace Isekai.Simulation.World;

/// <summary>Caps et directions, en degrés : 0 au nord, 90 à l'est. Au sol, x va vers l'est et z vers le sud.</summary>
public static class Compass
{
    /// <summary>Points de la rose, un tous les 45 degrés.</summary>
    public static readonly string[] Winds = { "N", "NE", "E", "SE", "S", "SO", "O", "NO" };

    /// <summary>Cap d'une direction au sol, de 0 à 360.</summary>
    public static float Bearing(float x, float z) => Wrap(MathF.Atan2(x, -z) * 180f / MathF.PI);

    /// <summary>De combien il faut tourner pour regarder par là : négatif à gauche, positif à droite (−180 à 180).</summary>
    public static float Turn(float heading, float bearing)
    {
        float turn = Wrap(bearing - heading);
        return turn > 180f ? turn - 360f : turn;
    }

    private static float Wrap(float degrees) => ((degrees % 360f) + 360f) % 360f;
}
