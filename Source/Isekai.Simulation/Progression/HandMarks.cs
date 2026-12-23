using System;

namespace Isekai.Simulation.Progression;

/// <summary>
/// Ce que l'aventure laisse sur les mains du héros (notes de conception §10.7) : une cicatrice par
/// défaite, la suie de la forge qui part avec le temps, un bandage après une plaie pansée.
/// </summary>
/// <remarks>Les temps sont en secondes de jeu. Rien ici ne change les règles du combat : c'est de la mémoire.</remarks>
public sealed class HandMarks
{
    /// <summary>Cicatrices visibles au plus ; les suivantes se confondent avec les anciennes.</summary>
    public const int MaxScars = 3;

    /// <summary>La suie s'efface en un jour de jeu.</summary>
    public const double SootLifetime = 1200;

    /// <summary>Un bandage se garde une demi-journée.</summary>
    public const double BandageLifetime = 600;

    private double _soot;
    private double _sootAt;
    private double _bandageUntil;

    public HandMarks(HandMarksSave? save = null)
    {
        if (save is null)
        {
            return;
        }

        Scars = Math.Clamp(save.Scars, 0, MaxScars);
        _soot = Math.Clamp(save.Soot, 0, 1);
        _sootAt = save.SootAt;
        _bandageUntil = save.BandageUntil;
    }

    public int Scars { get; private set; }

    /// <summary>Le héros est tombé : ça se voit.</summary>
    public void Scar() => Scars = Math.Min(MaxScars, Scars + 1);

    /// <summary>Travail salissant.</summary>
    /// <param name="amount">Part de suie ajoutée (0 à 1).</param>
    /// <param name="now">Temps de jeu.</param>
    public void Soil(double amount, double now)
    {
        _soot = Math.Clamp(Soot(now) + Math.Max(0, amount), 0, 1);
        _sootAt = now;
    }

    /// <summary>Suie restante (0 à 1).</summary>
    public double Soot(double now) => Math.Max(0, _soot - (Math.Max(0, now - _sootAt) / SootLifetime));

    /// <summary>Une plaie vient d'être pansée.</summary>
    public void Dress(double now) => _bandageUntil = now + BandageLifetime;

    public bool IsBandaged(double now) => now < _bandageUntil;

    /// <summary>Un bain (nuit à l'auberge) : plus de suie, plaie refermée.</summary>
    public void Wash()
    {
        _soot = 0;
        _bandageUntil = 0;
    }

    public HandMarksSave Capture() => new(Scars, _soot, _sootAt, _bandageUntil);
}

/// <summary>Traces sur les mains, dans une sauvegarde.</summary>
public sealed record HandMarksSave(int Scars = 0, double Soot = 0, double SootAt = 0, double BandageUntil = 0);
