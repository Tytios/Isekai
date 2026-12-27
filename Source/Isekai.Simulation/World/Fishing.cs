using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;

namespace Isekai.Simulation.World;

/// <summary>Une sorte de poisson : quand elle mord, et comment elle se défend.</summary>
/// <param name="Id">Identifiant stable : aussi celui de l'objet qu'on en tire.</param>
/// <param name="Weight">Fréquence, parmi celles qui mordent à cette heure.</param>
/// <param name="Seasons">Saisons où on la trouve (aucune : toute l'année).</param>
/// <param name="From">Heure où elle commence à mordre.</param>
/// <param name="To">Heure où elle s'arrête ; plus petite que <paramref name="From"/> : elle mord la nuit.</param>
/// <param name="Strength">Sa force : 0,3 un gardon, 1 un brochet.</param>
/// <param name="MinSize">Longueur, en centimètres.</param>
/// <param name="MaxSize">Longueur des plus belles.</param>
/// <param name="LikesRain">Elle ne sort que quand il pleut.</param>
public sealed record FishKind(string Id, int Weight, IReadOnlyList<Season> Seasons, double From, double To, double Strength, int MinSize, int MaxSize, bool LikesRain = false)
{
    public bool Bites(Season season, double hour, bool rain)
        => (Seasons.Count == 0 || Seasons.Contains(season)) && (!LikesRain || rain) && (From <= To ? hour >= From && hour < To : hour >= From || hour < To);
}

/// <summary>Ce qui est au bout du fil.</summary>
public sealed record Catch(FishKind Kind, int Size);

/// <summary>Carnet de pêche du héros.</summary>
public sealed record FishingSave
{
    /// <summary>Lancers : le même lancer donne toujours le même poisson, même en rechargeant.</summary>
    public int Casts { get; init; }

    /// <summary>La plus belle prise de chaque sorte, en centimètres.</summary>
    public Dictionary<string, int> Best { get; init; } = new();
}

/// <summary>Où l'on pêche, et ce qui mord.</summary>
public static class Fishing
{
    /// <summary>Un coin de pêche sur tant de dalles de rive.</summary>
    private const int Rarity = 3;

    /// <summary>Prises avant que le coin ne se vide pour un moment.</summary>
    public const int CatchesPerSpot = 4;

    /// <summary>La berge d'où l'on pêche dans cette dalle d'eau, ou rien si ce n'est pas un bon coin. Toujours la même pour une graine.</summary>
    public static HexCoord? BankOf(HexCoord water, Func<HexCoord, HexCell> world, int seed)
    {
        if (world(water).Terrain != HexTerrain.Water || Draw.For(seed, "fish-spot", water.Q, water.R).Next(0, Rarity) != 0)
        {
            return null;
        }

        List<HexCoord> banks = water.Neighbors().Where(n => world(n).IsWalkable).ToList();
        return banks.Count == 0 ? null : banks[Draw.For(seed, "fish-bank", water.Q, water.R).Next(0, banks.Count)];
    }

    /// <summary>Le poisson de ce lancer ; rien si rien ne mord à cette heure.</summary>
    public static Catch? Pick(IReadOnlyList<FishKind> kinds, Season season, double hour, bool rain, int seed, int cast)
    {
        List<FishKind> hungry = kinds.Where(k => k.Bites(season, hour, rain)).ToList();
        if (hungry.Count == 0)
        {
            return null;
        }

        SeededRandom random = Draw.For(seed, "fish", cast);
        int roll = random.Next(0, hungry.Sum(k => k.Weight));
        FishKind kind = hungry.First(k => (roll -= k.Weight) < 0);
        // Le plus petit de deux tirages : les belles pièces restent rares.
        double share = Math.Min(random.Next(0, 101), random.Next(0, 101)) / 100.0;
        return new Catch(kind, kind.MinSize + (int)Math.Round((kind.MaxSize - kind.MinSize) * share));
    }

    /// <summary>Note une prise.</summary>
    /// <returns>Le carnet à jour, et si c'est la plus belle de sa sorte.</returns>
    public static (FishingSave Log, bool Record) Note(FishingSave log, Catch fish)
    {
        int best = log.Best.GetValueOrDefault(fish.Kind.Id);
        return fish.Size <= best ? (log, false) : (log with { Best = new Dictionary<string, int>(log.Best) { [fish.Kind.Id] = fish.Size } }, best > 0);
    }
}

public enum FishingStage
{
    /// <summary>Le bouchon flotte.</summary>
    Waiting,

    /// <summary>Il plonge : c'est le moment.</summary>
    Bite,

    /// <summary>Le poisson est au bout.</summary>
    Fight,

    Landed,

    /// <summary>Raté : trop tôt, trop tard, fil cassé ou poisson parti.</summary>
    Lost,
}

/// <summary>Pourquoi l'on revient sans rien.</summary>
public enum FishingEnd
{
    None,
    TooSoon,
    TooLate,
    Snapped,
    GotAway,
}

/// <summary>
/// Une ligne à l'eau. On attend que le bouchon plonge, on ferre, puis on ramène en gardant la touche appuyée et en
/// relâchant quand le poisson tire : la ligne se tend, et casse si l'on s'entête.
/// </summary>
/// <remarks>Tout est écrit d'avance par la graine du lancer ; le temps passe seulement par <see cref="Tick"/>.</remarks>
public sealed class FishingLine
{
    /// <summary>Temps pour ferrer, en secondes.</summary>
    public const double BiteWindow = 1.25;

    /// <summary>Distance, au-delà de laquelle le poisson s'est décroché (1 : là où il a mordu).</summary>
    private const double Escape = 1.35;

    private readonly SeededRandom _random;
    private readonly List<double> _nibbles = new();
    private readonly double _biteAt;
    private double _time;
    private double _phase;

    public FishingLine(Catch fish, int seed, int cast)
    {
        Fish = fish;
        _random = Draw.For(seed, "fish-line", cast);
        _biteAt = 3 + (_random.Next(0, 61) / 10.0);
        // Il goûte avant de mordre : une ou deux petites secousses, à ne pas confondre.
        for (double at = 1.2 + (_random.Next(0, 12) / 10.0); at < _biteAt - 0.7; at += 1.4 + (_random.Next(0, 16) / 10.0))
        {
            _nibbles.Add(at);
        }

        _phase = Between(8, 14);
    }

    public Catch Fish { get; }

    public FishingStage Stage { get; private set; }

    public FishingEnd End { get; private set; }

    /// <summary>Ce qui reste à ramener : 1 au départ, 0 à nos pieds.</summary>
    public double Distance { get; private set; } = 1;

    /// <summary>Tension du fil, de 0 à 1 (il casse).</summary>
    public double Tension { get; private set; }

    /// <summary>Le poisson tire : on lui laisse du fil.</summary>
    public bool Pulling { get; private set; }

    /// <summary>Le bouchon vient de trembler (vrai le temps d'un pas).</summary>
    public bool Nibbled { get; private set; }

    public bool IsOver => Stage is FishingStage.Landed or FishingStage.Lost;

    /// <param name="delta">Secondes écoulées.</param>
    /// <param name="pressed">La touche vient d'être enfoncée.</param>
    /// <param name="held">Elle est tenue.</param>
    public void Tick(double delta, bool pressed, bool held)
    {
        Nibbled = false;
        if (IsOver)
        {
            return;
        }

        double before = _time;
        _time += delta;
        switch (Stage)
        {
            case FishingStage.Waiting:
                Nibbled = _nibbles.Any(n => n > before && n <= _time);
                if (pressed)
                {
                    Lose(FishingEnd.TooSoon);
                }
                else if (_time >= _biteAt)
                {
                    Stage = FishingStage.Bite;
                }

                break;
            case FishingStage.Bite:
                if (pressed)
                {
                    Stage = FishingStage.Fight;
                    Tension = 0.2;
                }
                else if (_time >= _biteAt + BiteWindow)
                {
                    Lose(FishingEnd.TooLate);
                }

                break;
            default:
                Pull(delta, held);
                break;
        }
    }

    private void Pull(double delta, bool held)
    {
        double strength = Fish.Kind.Strength;
        _phase -= delta;
        if (_phase <= 0)
        {
            Pulling = !Pulling;
            // Plus il est fort, plus il tire longtemps ; il reprend toujours son souffle.
            _phase = Pulling ? Between(6, 11) * (0.7 + (0.5 * strength)) : Between(11, 20);
        }

        if (held)
        {
            Distance -= delta * (Pulling ? 0.05 : 0.24 - (0.07 * strength));
            Tension += delta * (Pulling ? 0.25 + (1.05 * strength) : (0.35 * strength) - 0.25);
        }
        else
        {
            Distance += Pulling ? delta * 0.09 * strength : 0;
            Tension -= delta * 0.75;
        }

        Tension = Math.Max(0, Tension);
        if (Tension >= 1)
        {
            Lose(FishingEnd.Snapped);
        }
        else if (Distance >= Escape)
        {
            Lose(FishingEnd.GotAway);
        }
        else if (Distance <= 0)
        {
            (Distance, Stage) = (0, FishingStage.Landed);
        }
    }

    private void Lose(FishingEnd why) => (Stage, End) = (FishingStage.Lost, why);

    /// <summary>Une durée en secondes, donnée en dixièmes.</summary>
    private double Between(int low, int high) => _random.Next(low, high + 1) / 10.0;
}
