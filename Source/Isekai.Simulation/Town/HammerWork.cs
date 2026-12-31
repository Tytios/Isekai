using System;
using Isekai.Simulation.Common;

namespace Isekai.Simulation.Town;

/// <summary>
/// Le martelage d'une pièce (demande de l'auteur, 29/12/2026) : une étoile brille quelque part sur le métal, un cercle se
/// referme sur elle. Frapper au bon endroit, à l'instant où il la touche : le même geste qu'une parade (31/12/2026). Trois
/// coups justes font une belle pièce, quatre une pièce parfaite. Sinon elle est normale : on ne perd jamais rien.
/// </summary>
/// <remarks>
/// Les places vont de 0 à 1 le long de la pièce. Laisser passer une lueur ne coûte rien tant que le métal reste chaud
/// (<see cref="SpareGlimmers"/>) : sans cette limite, il suffirait d'attendre la plus facile.
/// </remarks>
public sealed class HammerWork
{
    /// <summary>Coups justes pour une belle pièce.</summary>
    public const int FineBlows = 3;

    /// <summary>Solidité en plus d'une belle pièce.</summary>
    public const double FineSolidity = 1.2;

    /// <summary>Dégâts d'une arme parfaite en plus, et PV d'une pièce de tenue parfaite.</summary>
    public const int PerfectPower = 1;
    public const int PerfectHp = 2;

    /// <summary>Exemplaires de plus quand on fabrique des choses qui se comptent : la moitié du lot, puis le lot entier.</summary>
    public static int Extra(int count, int good)
        => good >= Blows ? Math.Max(2, count) : good >= FineBlows ? Math.Max(1, count / 2) : 0;

    /// <summary>Coups pour finir une pièce.</summary>
    public const int Blows = 4;

    /// <summary>Lueurs qu'on peut laisser passer avant que le métal refroidisse.</summary>
    public const int SpareGlimmers = 2;

    /// <summary>Solidité en plus d'une pièce parfaite.</summary>
    public const double PerfectSolidity = 1.4;

    /// <summary>Expérience de métier en plus, pour ce qui ne s'use pas (un lingot, une pierre).</summary>
    public const double PerfectXp = 0.5;

    private const double Apart = 0.3;

    private readonly double _window;

    private readonly IRandom _random;
    private int _spare = SpareGlimmers;

    /// <param name="level">Niveau du métier : plus il est haut, plus la lueur dure.</param>
    /// <param name="random">Hasard à graine : la même pièce brille aux mêmes endroits.</param>
    public HammerWork(int level, IRandom random)
    {
        _random = random;
        _window = 0.085 + (0.011 * Math.Clamp(level, 1, 6));
        Closing = Pace();
        Spot = random.Next(0, 101) / 100.0;
    }

    /// <summary>Temps que met le cercle à toucher l'étoile, en secondes. Il change à chaque fois : on regarde, on ne compte pas.</summary>
    public double Closing { get; private set; }

    /// <summary>Écart toléré avant ou après, en secondes : de plus en plus court d'un coup à l'autre, plus large pour qui a du métier.</summary>
    public double Window => _window * (1.0 - (0.1 * Struck));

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

    public bool IsFine => Good >= FineBlows;

    /// <summary>Peut-elle encore devenir parfaite ?</summary>
    public bool CanBePerfect => !IsCold && Good == Struck;

    /// <summary>Donne un coup.</summary>
    /// <param name="at">Où il tombe, de 0 à 1.</param>
    /// <param name="reach">Écart toléré autour de la lueur.</param>
    /// <param name="off">Écart avec l'instant où le cercle touche l'étoile, en secondes (négatif : trop tôt).</param>
    /// <returns>Vrai si le coup est tombé au bon endroit, au bon moment.</returns>
    public bool Strike(double at, double reach, double off)
    {
        if (IsDone)
        {
            return false;
        }

        bool good = Math.Abs(off) <= Window && !IsCold && Math.Abs(at - Spot) <= reach;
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

    private double Pace() => _random.Next(62, 105) / 100.0;

    // Assez loin de la précédente pour qu'il faille vraiment viser.
    private void Move()
    {
        double from = Spot;
        do
        {
            Spot = _random.Next(0, 101) / 100.0;
        }
        while (Math.Abs(Spot - from) < Apart);
        Closing = Pace();
    }
}
