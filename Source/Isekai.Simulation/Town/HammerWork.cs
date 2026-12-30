using System;
using Isekai.Simulation.Common;

namespace Isekai.Simulation.Town;

/// <summary>
/// Le martelage d'une pièce (demande de l'auteur, 29/12/2026) : le métal brille à un endroit, un instant, puis ailleurs.
/// Frapper là où ça brille, à chaque coup, donne une pièce parfaite. Sinon la pièce est normale : on ne perd jamais rien.
/// </summary>
/// <remarks>
/// Les places vont de 0 à 1 le long de la pièce. Laisser passer une lueur ne coûte rien tant que le métal reste chaud
/// (<see cref="SpareGlimmers"/>) : sans cette limite, il suffirait d'attendre la plus facile.
/// </remarks>
public sealed class HammerWork
{
    /// <summary>Coups pour finir une pièce.</summary>
    public const int Blows = 4;

    /// <summary>Lueurs qu'on peut laisser passer avant que le métal refroidisse.</summary>
    public const int SpareGlimmers = 2;

    /// <summary>Solidité en plus d'une pièce parfaite.</summary>
    public const double PerfectSolidity = 1.25;

    /// <summary>Expérience de métier en plus, pour ce qui ne s'use pas (un lingot, une pierre).</summary>
    public const double PerfectXp = 0.5;

    private const double Apart = 0.3;

    private readonly IRandom _random;
    private int _spare = SpareGlimmers;

    /// <param name="level">Niveau du métier : plus il est haut, plus la lueur dure.</param>
    /// <param name="random">Hasard à graine : la même pièce brille aux mêmes endroits.</param>
    public HammerWork(int level, IRandom random)
    {
        _random = random;
        Shine = 1.15 + (0.12 * Math.Max(1, level));
        Spot = random.Next(0, 101) / 100.0;
    }

    /// <summary>Durée d'une lueur, en secondes.</summary>
    public double Shine { get; }

    /// <summary>Où ça brille.</summary>
    public double Spot { get; private set; }

    public int Struck { get; private set; }

    /// <summary>Coups tombés au bon endroit.</summary>
    public int Good { get; private set; }

    public bool IsDone => Struck >= Blows;

    /// <summary>Lueurs qu'on peut encore laisser passer.</summary>
    public int Spare => Math.Max(0, _spare);

    /// <summary>Le métal est trop froid pour briller encore.</summary>
    public bool IsCold => _spare < 0;

    public bool IsPerfect => Good == Blows;

    /// <summary>Peut-elle encore devenir parfaite ?</summary>
    public bool CanBePerfect => !IsCold && Good == Struck;

    /// <summary>Donne un coup.</summary>
    /// <param name="at">Où il tombe, de 0 à 1.</param>
    /// <param name="reach">Écart toléré autour de la lueur.</param>
    /// <param name="lit">La lueur est encore là.</param>
    /// <returns>Vrai si le coup est tombé là où ça brillait.</returns>
    public bool Strike(double at, double reach, bool lit)
    {
        if (IsDone)
        {
            return false;
        }

        bool good = lit && !IsCold && Math.Abs(at - Spot) <= reach;
        Struck++;
        Good += good ? 1 : 0;
        Move();
        return good;
    }

    /// <summary>La lueur s'éteint sans qu'on ait frappé ; elle revient ailleurs, ou plus du tout.</summary>
    public void Fade()
    {
        _spare--;
        Move();
    }

    // Assez loin de la précédente pour qu'il faille vraiment viser.
    private void Move()
    {
        double from = Spot;
        do
        {
            Spot = _random.Next(0, 101) / 100.0;
        }
        while (Math.Abs(Spot - from) < Apart);
    }
}
