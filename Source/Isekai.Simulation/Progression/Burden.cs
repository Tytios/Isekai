using System;

namespace Isekai.Simulation.Progression;

/// <summary>
/// Le poids du sac (demande de l'auteur du 24/12/2026) : aucune case à remplir, mais des épaules qui
/// tirent. Plus on est chargé, moins on avance vite ; beaucoup trop chargé, on n'avance plus du tout.
/// </summary>
/// <remarks>Ce qu'on porte sur soi (tenue, armes) ne compte pas : seul le sac pèse.</remarks>
public static class Burden
{
    /// <summary>Ce qu'un héros de niveau 1 porte sans peiner, en kilos.</summary>
    public const double BaseCapacity = 30;

    public const double PerLevel = 1.5;

    /// <summary>En dessous de cette part, on ne sent rien.</summary>
    public const double Comfort = 0.7;

    /// <summary>Au-delà, on ne court plus.</summary>
    public const double NoSprint = 1.2;

    /// <summary>Au-delà, on ne bouge plus.</summary>
    public const double Crushed = 2.0;

    /// <param name="level">Niveau du héros.</param>
    /// <param name="saddle">Ce que porte sa monture.</param>
    public static double Capacity(int level, double saddle = 0) => BaseCapacity + (PerLevel * (Math.Max(1, level) - 1)) + saddle;

    /// <summary>Part de la vitesse qui reste, pour une charge donnée (1 : le sac est plein).</summary>
    public static double Speed(double load) => load <= Comfort ? 1
        : load <= 1 ? 1 - ((load - Comfort) / (1 - Comfort) * 0.1)
        : load < Crushed ? 0.9 - ((load - 1) / (Crushed - 1) * 0.65)
        : 0;

    public static bool CanSprint(double load) => load <= NoSprint;

    /// <summary>Ce qu'on en dit au joueur.</summary>
    public static string Describe(double load) => load <= Comfort ? "léger"
        : load <= 1 ? "bien rempli"
        : load <= NoSprint ? "lourd : tu ralentis"
        : load < Crushed ? "surchargé : tu ne peux plus courir"
        : "écrasé : tu ne peux plus avancer";
}
