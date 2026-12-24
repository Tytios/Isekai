using System;
using System.Collections.Generic;
using Isekai.Simulation.Common;

namespace Isekai.Simulation.Town;

/// <summary>Un temps fort d'une bagarre de taverne.</summary>
public enum BrawlMove
{
    /// <summary>Le maladroit bouscule quelqu'un, dont la chope se renverse.</summary>
    Bump,

    /// <summary>Le bousculé se lève.</summary>
    StandUp,
    Shout,
    Shove,
    Punch,
    Kick,

    /// <summary>Le tenancier s'interpose.</summary>
    Part,

    /// <summary>« Bon, bon… »</summary>
    Calm,

    /// <summary>Les deux se serrent la main.</summary>
    Shake,

    /// <summary>« Tournée générale ! »</summary>
    Round,
}

/// <summary>Un moment de la bagarre.</summary>
/// <param name="At">Secondes depuis le début.</param>
/// <param name="Who">Qui agit : <see cref="TavernBrawl.Clumsy"/>, <see cref="TavernBrawl.Bumped"/> ou <see cref="TavernBrawl.Keeper"/>.</param>
/// <param name="Move">Ce qu'il fait.</param>
/// <param name="Blocked">Pour un coup : l'autre l'a paré.</param>
public sealed record BrawlBeat(double At, int Who, BrawlMove Move, bool Blocked = false);

/// <summary>
/// Les bagarres de taverne : on vit serrés, l'un bouscule l'autre, une chope vole, deux ou trois coups
/// partent… et tout finit par une poignée de main et une tournée générale. Jamais de blessé.
/// </summary>
/// <remarks>Seuls le moment et le déroulé sont décidés ici ; l'affichage choisit les deux voisins et les anime.</remarks>
public sealed class TavernBrawl
{
    public const int Clumsy = 0;
    public const int Bumped = 1;
    public const int Keeper = 2;

    /// <summary>En dessous, la salle est trop calme pour qu'on se marche dessus.</summary>
    public const int MinCrowd = 10;

    /// <summary>Temps d'un échange de coups.</summary>
    public const double BlowSeconds = 1.6;

    private readonly IRandom _random;
    private double _nextAt;

    public TavernBrawl(IRandom random) => _random = random;

    /// <summary>Le héros entre : rien n'éclate avant qu'il ait eu le temps de regarder la salle.</summary>
    public void Settle(double now) => _nextAt = now + _random.Next(45, 160);

    /// <summary>Est-ce le moment ? Il faut du monde, et l'heure où l'on a déjà bu.</summary>
    public bool IsDue(double now, double hour, int seated) => now >= _nextAt && seated >= MinCrowd && (hour is >= 17 or < 3);

    /// <summary>Qui a eu le dessus : celui qui a placé le plus de coups ; −1 à égalité.</summary>
    public static int Winner(IEnumerable<BrawlBeat> beats)
    {
        int lead = 0;
        foreach (BrawlBeat beat in beats)
        {
            if (beat.Move is BrawlMove.Punch or BrawlMove.Kick && !beat.Blocked)
            {
                lead += beat.Who == Clumsy ? 1 : -1;
            }
        }

        return lead > 0 ? Clumsy : lead < 0 ? Bumped : -1;
    }

    /// <summary>Écrit la bagarre, et laisse la salle tranquille pour un bon moment ensuite.</summary>
    public IReadOnlyList<BrawlBeat> Start(double now)
    {
        _nextAt = now + _random.Next(260, 520);
        var beats = new List<BrawlBeat>
        {
            new(0, Clumsy, BrawlMove.Bump),
            new(0.9, Bumped, BrawlMove.StandUp),
            new(2.6, Bumped, BrawlMove.Shout),
            new(4.6, Clumsy, BrawlMove.Shout),
            new(6.4, Bumped, BrawlMove.Shove),
        };
        double t = 8.0;
        int attacker = Clumsy;
        int inARow = 0;
        int blows = _random.Next(3, 6);
        for (int i = 0; i < blows; i++)
        {
            beats.Add(new BrawlBeat(t, attacker, _random.Next(0, 100) < 75 ? BrawlMove.Punch : BrawlMove.Kick, _random.Next(0, 100) < 40));
            t += BlowSeconds;
            // On rend les coups ; personne n'en donne plus de deux de suite.
            bool again = inARow == 0 && _random.Next(0, 100) < 25;
            inARow = again ? 1 : 0;
            attacker = again ? attacker : Bumped - attacker;
        }

        beats.Add(new BrawlBeat(t, Keeper, BrawlMove.Part));
        beats.Add(new BrawlBeat(t + 1.4, Clumsy, BrawlMove.Calm));
        beats.Add(new BrawlBeat(t + 2.0, Bumped, BrawlMove.Calm));
        beats.Add(new BrawlBeat(t + 4.8, Clumsy, BrawlMove.Shake));
        beats.Add(new BrawlBeat(t + 4.8, Bumped, BrawlMove.Shake));
        beats.Add(new BrawlBeat(t + 8.0, Keeper, BrawlMove.Round));
        return beats;
    }
}
