using System;

namespace Isekai.Simulation.Feel;

/// <summary>Réglages du ressenti d'un coup (notes de conception §4.1), venus des données.</summary>
public sealed record ImpactTuning
{
    /// <summary>Arrêt sur image d'un petit coup, en secondes.</summary>
    public double MinHitstop { get; init; } = 0.05;

    /// <summary>Arrêt sur image d'un coup qui emporte une grosse part des PV.</summary>
    public double MaxHitstop { get; init; } = 0.11;

    /// <summary>Secousse (« trauma », de 0 à 1) d'un petit coup.</summary>
    public float MinTrauma { get; init; } = 0.18f;

    /// <summary>Secousse d'un coup énorme.</summary>
    public float MaxTrauma { get; init; } = 0.75f;

    /// <summary>
    /// Part des PV de la cible qui donne l'effet maximal : 0,4 = un coup qui retire 40 % des PV
    /// secoue autant que possible.
    /// </summary>
    public float FullImpactRatio { get; init; } = 0.4f;

    /// <summary>Gravité ajoutée aux coups lourds (coup préparé, coup de grâce).</summary>
    public float HeavyBonus { get; init; } = 0.35f;

    /// <summary>Multiplicateur réglé par le joueur (0 = pas de tremblement, confort).</summary>
    public float ShakeScale { get; init; } = 1f;
}

/// <summary>Effet d'un coup : durée de l'arrêt sur image, secousse, taille du chiffre de dégâts.</summary>
/// <param name="Severity">Gravité de 0 (égratignure) à 1 (coup énorme).</param>
/// <param name="Hitstop">Arrêt sur image, en secondes.</param>
/// <param name="Trauma">Secousse de caméra à ajouter (0 à 1).</param>
/// <param name="TextScale">Taille du chiffre de dégâts (1 = normal).</param>
public readonly record struct ImpactProfile(float Severity, double Hitstop, float Trauma, float TextScale);

/// <summary>
/// Calcule le ressenti d'un coup à partir de son poids réel : un coup qui retire beaucoup de PV
/// doit se sentir plus fort qu'une égratignure. Pur calcul, testable sans le moteur.
/// </summary>
public static class ImpactFeel
{
    /// <summary>Ressenti d'un coup de <paramref name="damage"/> sur une cible de <paramref name="targetMaxHp"/> PV.</summary>
    /// <param name="damage">Dégâts réellement subis.</param>
    /// <param name="targetMaxHp">PV maximum de la cible.</param>
    /// <param name="heavy">Coup lourd (coup préparé, coup fatal) : plus de poids.</param>
    /// <param name="tuning">Réglages (données).</param>
    public static ImpactProfile Of(int damage, int targetMaxHp, bool heavy, ImpactTuning tuning)
    {
        if (damage <= 0)
        {
            return new ImpactProfile(0f, 0, 0f, 1f);
        }

        float ratio = damage / (float)Math.Max(1, targetMaxHp);
        float severity = Math.Clamp(ratio / tuning.FullImpactRatio + (heavy ? tuning.HeavyBonus : 0f), 0f, 1f);
        double hitstop = tuning.MinHitstop + (tuning.MaxHitstop - tuning.MinHitstop) * severity;
        float trauma = (tuning.MinTrauma + (tuning.MaxTrauma - tuning.MinTrauma) * severity) * Math.Max(0f, tuning.ShakeScale);
        return new ImpactProfile(severity, hitstop, trauma, 1f + 0.6f * severity);
    }
}

/// <summary>
/// Secousse de caméra par « trauma » : chaque coup ajoute du trauma (plafonné à 1), qui décroît
/// avec le temps. L'amplitude vaut trauma² : les petits coups restent discrets, les gros
/// secouent nettement, et plusieurs coups rapprochés s'additionnent sans exploser.
/// </summary>
public sealed class Trauma
{
    /// <summary>Trauma perdu par seconde.</summary>
    public float DecayPerSecond { get; init; } = 1.6f;

    public float Value { get; private set; }

    /// <summary>Amplitude de la secousse, de 0 à 1.</summary>
    public float Shake => Value * Value;

    public void Add(float amount) => Value = Math.Clamp(Value + amount, 0f, 1f);

    public void Decay(double seconds) => Value = Math.Max(0f, Value - DecayPerSecond * (float)seconds);
}
