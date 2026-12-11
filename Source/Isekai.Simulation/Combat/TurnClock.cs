using System;

namespace Isekai.Simulation.Combat;

/// <summary>
/// Temps de réflexion d'un joueur en combat, « façon sablier » (notes de conception §12).
/// </summary>
/// <remarks>
/// <para>
/// Chaque tour apporte <see cref="TurnSeconds"/> secondes. Les secondes non utilisées sont
/// reportées sur le tour suivant, sans que le temps disponible pour un tour dépasse
/// <see cref="MaxSeconds"/>. Jouer vite un tour facile laisse donc plus de temps pour un tour
/// difficile, sans permettre d'accumuler plusieurs minutes.
/// </para>
/// <para>
/// Exemple avec 30 s par tour et 60 s au plus : on joue en 10 s, il reste 20 s ; le tour suivant
/// dispose de 20 + 30 = 50 s. Si on n'en utilise que 5, il en reste 45 ; le tour d'après dispose
/// de 60 s (et non 75).
/// </para>
/// <para>
/// Le temps ne s'écoule que via <see cref="Tick"/> : l'affichage ne l'appelle que lorsque le
/// joueur a vraiment la main (pas pendant les animations ni le tour des monstres).
/// </para>
/// </remarks>
public sealed class TurnClock
{
    private double _banked;

    /// <param name="turnSeconds">Secondes apportées par chaque tour.</param>
    /// <param name="maxSeconds">Temps maximal disponible pour un tour (report compris).</param>
    public TurnClock(double turnSeconds, double maxSeconds)
    {
        if (turnSeconds <= 0 || maxSeconds < turnSeconds)
        {
            throw new ArgumentOutOfRangeException(nameof(maxSeconds), "Il faut 0 < secondes par tour ≤ maximum.");
        }

        TurnSeconds = turnSeconds;
        MaxSeconds = maxSeconds;
    }

    public double TurnSeconds { get; }

    public double MaxSeconds { get; }

    /// <summary>Secondes restantes pour le tour en cours.</summary>
    public double Remaining { get; private set; }

    /// <summary>Un tour est-il en cours ?</summary>
    public bool IsRunning { get; private set; }

    /// <summary>Le temps du tour en cours est-il écoulé ?</summary>
    public bool IsExpired => IsRunning && Remaining <= 0;

    /// <summary>Début d'un tour : report du tour précédent + temps du tour, plafonné.</summary>
    public void StartTurn()
    {
        Remaining = Math.Min(MaxSeconds, _banked + TurnSeconds);
        _banked = 0;
        IsRunning = true;
    }

    /// <summary>Fait s'écouler le temps. Renvoie vrai au moment où il vient de s'épuiser.</summary>
    /// <param name="seconds">Temps écoulé depuis le dernier appel.</param>
    public bool Tick(double seconds)
    {
        if (!IsRunning || Remaining <= 0)
        {
            return false;
        }

        Remaining = Math.Max(0, Remaining - Math.Max(0, seconds));
        return Remaining <= 0;
    }

    /// <summary>Fin du tour : le temps restant est mis de côté pour le prochain tour.</summary>
    public void EndTurn()
    {
        if (!IsRunning)
        {
            return;
        }

        _banked = Remaining;
        Remaining = 0;
        IsRunning = false;
    }
}
