using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Common;

namespace Isekai.Simulation.Town;

public enum ThirteenOutcome
{
    Playing,
    Won,

    Lost,

    /// <summary>Même score : chacun reprend sa mise.</summary>
    Even,
}

/// <summary>
/// « Le Treize », jeu de dés des tavernes : on lance les dés un à un pour s'approcher de treize, sans le
/// dépasser. Le héros joue d'abord et choisit quand s'arrêter ; l'habitué joue ensuite.
/// </summary>
/// <remarks>
/// Un jeu inventé, exprès : pas de jeu de casino réel, de petites mises, et un nombre de parties limité par
/// jour. La règle de l'habitué est fixe, et le jeu est presque équitable (voir les tests) : on vient pour la
/// partie, pas pour s'enrichir.
/// </remarks>
public sealed class ThirteenGame
{
    public const int Goal = 13;

    /// <summary>L'habitué s'arrête dès qu'il a au moins ce score.</summary>
    public const int RivalStops = 10;

    /// <summary>Parties par jour et par taverne : après, plus personne ne veut jouer.</summary>
    public const int GamesPerDay = 4;

    private readonly IRandom _random;
    private readonly List<int> _hero = new();
    private readonly List<int> _rival = new();

    /// <summary>Une partie commence avec deux dés déjà lancés.</summary>
    public ThirteenGame(IRandom random)
    {
        _random = random;
        _hero.Add(Die());
        _hero.Add(Die());
    }

    public IReadOnlyList<int> Hero => _hero;

    public IReadOnlyList<int> Rival => _rival;

    public int HeroTotal => _hero.Sum();

    public int RivalTotal => _rival.Sum();

    public ThirteenOutcome Outcome { get; private set; }

    /// <summary>Encore un dé. Au-delà de treize, c'est perdu ; à treize, inutile d'insister.</summary>
    public int Throw()
    {
        int die = Die();
        _hero.Add(die);
        if (HeroTotal > Goal)
        {
            Outcome = ThirteenOutcome.Lost;
        }
        else if (HeroTotal == Goal)
        {
            Stop();
        }

        return die;
    }

    /// <summary>Le héros s'arrête : à l'autre de jouer.</summary>
    public ThirteenOutcome Stop()
    {
        if (Outcome != ThirteenOutcome.Playing)
        {
            return Outcome;
        }

        while (RivalTotal < RivalStops)
        {
            _rival.Add(Die());
        }

        return Outcome = RivalTotal == HeroTotal ? ThirteenOutcome.Even
            : RivalTotal <= Goal && RivalTotal > HeroTotal ? ThirteenOutcome.Lost
            : ThirteenOutcome.Won;
    }

    /// <summary>Ce que la partie change à la bourse, pour cette mise.</summary>
    public int Payout(int stake) => Outcome switch
    {
        ThirteenOutcome.Won => stake,
        ThirteenOutcome.Lost => -stake,
        _ => 0,
    };

    private int Die() => _random.Next(1, 7);
}
