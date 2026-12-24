using System;

namespace Isekai.Simulation.Feel;

/// <summary>
/// Une action qui compte se garde appuyée : le cercle se remplit, et l'action part quand il est plein. Relâcher le
/// vide aussitôt ; il faut relâcher avant de recommencer, pour ne pas enchaîner deux actions sans le vouloir.
/// </summary>
public sealed class HoldGauge
{
    /// <summary>Attaquer : juste assez pour ne pas le faire par erreur.</summary>
    public const float Attack = 0.35f;

    /// <summary>Ramasser, débiter, vider un coffre : on prend le temps.</summary>
    public const float Collect = 0.75f;

    private object? _target;
    private bool _spent;

    /// <summary>De 0 à 1.</summary>
    public float Level { get; private set; }

    /// <summary>Fait avancer le temps.</summary>
    /// <param name="held">La touche est enfoncée.</param>
    /// <param name="target">Sur quoi elle agit : changer de cible repart de zéro.</param>
    /// <param name="needed">Secondes à tenir.</param>
    /// <param name="seconds">Temps écoulé.</param>
    /// <returns>Vrai à l'instant où l'action part.</returns>
    public bool Tick(bool held, object? target, float needed, float seconds)
    {
        if (!Equals(target, _target))
        {
            _target = target;
            Level = 0f;
        }

        if (!held)
        {
            _spent = false;
            Level = 0f;
            return false;
        }

        if (_spent || target is null)
        {
            return false;
        }

        Level = Math.Min(1f, Level + (seconds / Math.Max(0.01f, needed)));
        if (Level < 1f)
        {
            return false;
        }

        _spent = true;
        Level = 0f;
        return true;
    }

    /// <summary>L'appui en cours a déjà servi (menu, simple appui) : il faut relâcher.</summary>
    public void Spend()
    {
        _spent = true;
        Level = 0f;
    }
}
