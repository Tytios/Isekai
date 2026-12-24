using System;

namespace Isekai.Simulation.Progression;

/// <summary>Règles du sprint en exploration (notes de conception §9.1).</summary>
public sealed record SprintRules
{
    /// <summary>Vitesse du sprint, par rapport à la marche.</summary>
    public float SpeedMultiplier { get; init; } = 1.7f;

    /// <summary>Durée d'un sprint à plein souffle, en secondes.</summary>
    public float Seconds { get; init; } = 6f;

    /// <summary>Temps pour retrouver tout son souffle, en secondes.</summary>
    public float RecoverySeconds { get; init; } = 8f;

    /// <summary>À bout de souffle, part à retrouver avant de pouvoir repartir.</summary>
    public float RestartAt { get; init; } = 0.35f;

    /// <summary>Secondes de sprint pour 1 point d'endurance.</summary>
    public float SecondsPerStaminaPoint { get; init; } = 3f;
}

/// <summary>
/// Souffle du héros : ce qui limite un sprint. Il revient vite, contrairement à l'endurance
/// (<see cref="Stamina"/>), que chaque sprint entame aussi un peu.
/// </summary>
public sealed class Breath
{
    private float _effort;

    public Breath(SprintRules rules) => Rules = rules;

    public SprintRules Rules { get; }

    /// <summary>De 0 (à bout) à 1.</summary>
    public float Level { get; private set; } = 1f;

    /// <summary>Souffle de la monture, par rapport à celui du héros (1 : à pied).</summary>
    public float Mount { get; set; } = 1f;

    /// <summary>À bout de souffle : il faut récupérer avant de repartir.</summary>
    public bool Winded { get; private set; }

    /// <summary>Fait avancer le temps.</summary>
    /// <param name="wants">Le joueur veut sprinter, et le héros avance.</param>
    /// <param name="seconds">Temps écoulé.</param>
    /// <param name="stamina">Endurance : très fatigué, le souffle est deux fois plus court ; épuisé, pas de sprint.</param>
    /// <returns>Vrai si le héros sprinte.</returns>
    public bool Tick(bool wants, float seconds, Stamina stamina)
    {
        if (wants && !Winded && stamina.CanEngage)
        {
            float length = Rules.Seconds * Mount * (stamina.Stage >= FatigueStage.Weary ? 0.5f : 1f);
            Level = Math.Max(0f, Level - (seconds / Math.Max(0.1f, length)));
            Winded = Level <= 0f;
            _effort += seconds;
            if (_effort >= Rules.SecondsPerStaminaPoint)
            {
                _effort -= Rules.SecondsPerStaminaPoint;
                stamina.Tire(1);
            }

            return true;
        }

        Level = Math.Min(1f, Level + (seconds / Math.Max(0.1f, Rules.RecoverySeconds)));
        Winded = Winded && Level < Rules.RestartAt;
        return false;
    }
}
