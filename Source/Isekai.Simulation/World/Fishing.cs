using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Progression;

namespace Isekai.Simulation.World;

/// <summary>Une sorte de poisson : quand elle mord, et comment elle se défend.</summary>
/// <param name="Id">Identifiant stable : aussi celui de l'objet qu'on en tire.</param>
/// <param name="Weight">Fréquence, parmi celles qui mordent à cette heure.</param>
/// <param name="Seasons">Saisons où on la trouve (aucune : toute l'année).</param>
/// <param name="From">Heure où elle commence à mordre.</param>
/// <param name="To">Heure où elle s'arrête ; plus petite que <paramref name="From"/> : elle mord la nuit.</param>
/// <param name="Strength">Sa force : 0,3 un gardon, 1 un brochet. Plus elle est grande, plus la bande est mince et l'anneau rapide.</param>
/// <param name="MinSize">Longueur, en centimètres.</param>
/// <param name="MaxSize">Longueur des plus belles.</param>
/// <param name="LikesRain">Elle ne sort que quand il pleut.</param>
/// <param name="Length">Bons gestes qu'il faut pour en ramener une de taille moyenne : la longueur de la barre.</param>
/// <param name="Near">Distance du point de départ, en cases, à partir de laquelle on en trouve.</param>
/// <param name="Far">Distance au-delà de laquelle on n'en trouve plus (0 : partout).</param>
/// <param name="IsRare">Elle ne vit que dans quelques coins, toujours les mêmes.</param>
public sealed record FishKind(string Id, int Weight, IReadOnlyList<Season> Seasons, double From, double To, double Strength, int MinSize, int MaxSize, bool LikesRain = false, int Length = 4, int Near = 0, int Far = 0, bool IsRare = false)
{
    /// <summary>Trouve-t-on cette sorte aussi loin du point de départ ?</summary>
    public bool LivesAt(int distance) => distance >= Near && (Far <= 0 || distance <= Far);

    public bool Bites(Season season, double hour, bool rain)
        => (Seasons.Count == 0 || Seasons.Contains(season)) && (!LikesRain || rain) && (From <= To ? hour >= From && hour < To : hour >= From || hour < To);
}

/// <summary>Ce qui est au bout du fil.</summary>
public sealed record Catch(FishKind Kind, int Size);

/// <summary>Une canne : plus elle est bonne, plus elle pardonne.</summary>
/// <param name="Id">L'objet.</param>
/// <param name="Reach">Largeur de la bande à viser (1 : la canne de base).</param>
public sealed record FishingRod(string Id, double Reach)
{
    /// <summary>Usure d'une partie, puis de chaque geste raté, puis d'un fil cassé.</summary>
    public const int CastWear = 1;
    public const int MissWear = 1;
    public const int SnapWear = 3;

    /// <summary>Usée, elle répond moins bien. Au bout du rouleau, elle pêche encore, mais il faut une main de maître.</summary>
    public double ReachWhen(Condition condition) => Reach * condition switch { Condition.Spent => 0.55, Condition.Worn => 0.85, _ => 1 };
}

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

    /// <summary>Un coin sur tant abrite une espèce rare.</summary>
    private const int RareSpots = 3;

    /// <summary>L'espèce rare de ce coin, toujours la même ; rien pour la plupart.</summary>
    public static FishKind? RareOf(HexCoord water, IReadOnlyList<FishKind> kinds, int seed)
    {
        List<FishKind> rares = kinds.Where(k => k.IsRare && k.LivesAt(water.DistanceTo(HexCoord.Zero))).ToList();
        SeededRandom random = Draw.For(seed, "fish-rare", water.Q, water.R);
        return rares.Count == 0 || random.Next(0, RareSpots) != 0 ? null : rares[random.Next(0, rares.Count)];
    }

    /// <summary>Ce qu'on trouve dans ce coin : les espèces de la région, et sa rareté s'il en a une.</summary>
    public static IReadOnlyList<FishKind> KindsAt(HexCoord water, IReadOnlyList<FishKind> kinds, int seed)
    {
        FishKind? rare = RareOf(water, kinds, seed);
        return kinds.Where(k => k.IsRare ? k == rare : k.LivesAt(water.DistanceTo(HexCoord.Zero))).ToList();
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

    /// <summary>Raté : trop tôt, trop tard, ou fil cassé.</summary>
    Lost,
}

/// <summary>Pourquoi l'on revient sans rien.</summary>
public enum FishingEnd
{
    None,
    TooSoon,
    TooLate,
    Snapped,
}

/// <summary>Un geste à réussir : l'anneau se resserre pendant <paramref name="Lead"/> secondes, on appuie quand il est dans la bande.</summary>
/// <param name="Number">Rang du geste, à partir de 1.</param>
/// <param name="Lead">Secondes jusqu'au bon moment.</param>
/// <param name="Window">Écart toléré autour du bon moment.</param>
/// <param name="Perfect">Écart pour un geste parfait.</param>
public sealed record FishingStroke(int Number, double Lead, double Window, double Perfect);

/// <summary>
/// Une ligne à l'eau. On attend que le bouchon plonge, on ferre, puis chaque geste réussi ramène le poisson d'un cran.
/// Trois ratés, et le fil casse (demande de l'auteur : comme les coups dynamiques des combats).
/// </summary>
/// <remarks>Tout est écrit d'avance par la graine du lancer ; le temps passe seulement par <see cref="Tick"/>.</remarks>
public sealed class FishingLine
{
    /// <summary>Temps pour ferrer, en secondes.</summary>
    public const double BiteWindow = 1.25;

    /// <summary>Gestes ratés avant que le fil ne casse.</summary>
    public const int MaxMisses = 3;

    /// <summary>Un geste parfait ramène le poisson de tant de crans.</summary>
    private const double PerfectPull = 1.6;

    /// <summary>Raté, le poisson reprend un peu de fil.</summary>
    private const double Slack = 0.5;

    private const double BaseWindow = 0.2;
    private const double TightestWindow = 0.045;

    private readonly SeededRandom _random;
    private readonly List<double> _nibbles = new();
    private readonly double _biteAt;
    private readonly double _window;
    private double _time;
    private double _rest;
    private double _pulled;

    /// <param name="fish">Ce qui va mordre.</param>
    /// <param name="seed">Graine du monde.</param>
    /// <param name="cast">Numéro du lancer.</param>
    /// <param name="reach">Largeur de bande que donne la canne.</param>
    /// <param name="eager">Le poisson est pressé : il mord en moitié moins de temps.</param>
    public FishingLine(Catch fish, int seed, int cast, double reach = 1, bool eager = false)
    {
        Fish = fish;
        _random = Draw.For(seed, "fish-line", cast);
        _biteAt = (3 + (_random.Next(0, 61) / 10.0)) * (eager ? 0.5 : 1);
        // Il goûte avant de mordre : une ou deux petites secousses, à ne pas confondre.
        for (double at = 1.2 + (_random.Next(0, 12) / 10.0); at < _biteAt - 0.7; at += 1.4 + (_random.Next(0, 16) / 10.0))
        {
            _nibbles.Add(at);
        }

        double strength = fish.Kind.Strength;
        _window = Math.Max(TightestWindow, BaseWindow * (1.2 - (0.72 * strength)) * reach);
        double share = fish.Kind.MaxSize <= fish.Kind.MinSize ? 0.5 : (fish.Size - fish.Kind.MinSize) / (double)(fish.Kind.MaxSize - fish.Kind.MinSize);
        Length = Math.Max(2, (int)Math.Round(fish.Kind.Length * (0.85 + (0.4 * share))));
        Stroke = NextStroke();
    }

    public Catch Fish { get; }

    public FishingStage Stage { get; private set; }

    public FishingEnd End { get; private set; }

    /// <summary>Crans de la barre : plus l'espèce est coriace et la bête grosse, plus elle est longue.</summary>
    public int Length { get; }

    /// <summary>Ce qui est déjà ramené, de 0 à 1.</summary>
    public double Progress => Math.Clamp(_pulled / Length, 0, 1);

    public int Misses { get; private set; }

    /// <summary>Le geste en cours ou, pendant le répit, celui qui vient.</summary>
    public FishingStroke Stroke { get; private set; }

    /// <summary>Secondes depuis que l'anneau de ce geste est parti ; négatif : on souffle.</summary>
    public double Elapsed => -_rest;

    /// <summary>Résultat du geste qui vient de finir (seulement pendant le pas où il finit).</summary>
    public DefenseOutcome Verdict { get; private set; }

    /// <summary>Écart de l'appui avec le bon moment, pour dire « trop tôt » ou « trop tard » ; rien si on n'a pas appuyé.</summary>
    public double? Offset { get; private set; }

    /// <summary>Le bouchon vient de trembler (vrai le temps d'un pas).</summary>
    public bool Nibbled { get; private set; }

    public bool IsOver => Stage is FishingStage.Landed or FishingStage.Lost;

    /// <param name="delta">Secondes écoulées.</param>
    /// <param name="pressed">La touche vient d'être enfoncée.</param>
    public void Tick(double delta, bool pressed)
    {
        (Nibbled, Verdict) = (false, DefenseOutcome.None);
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
                    _rest = 0.7;
                }
                else if (_time >= _biteAt + BiteWindow)
                {
                    Lose(FishingEnd.TooLate);
                }

                break;
            default:
                Pull(delta, pressed);
                break;
        }
    }

    private void Pull(double delta, bool pressed)
    {
        _rest -= delta;
        // Pendant le répit, appuyer ne coûte rien : le doigt peut traîner du geste d'avant.
        if (Elapsed < 0 || (!pressed && Elapsed <= Stroke.Lead + Stroke.Window))
        {
            return;
        }

        Offset = pressed ? Elapsed - Stroke.Lead : null;
        double gap = Math.Abs(Offset ?? double.MaxValue);
        Verdict = gap <= Stroke.Perfect ? DefenseOutcome.Perfect : gap <= Stroke.Window ? DefenseOutcome.Parried : DefenseOutcome.Missed;
        if (Verdict == DefenseOutcome.Missed)
        {
            _pulled = Math.Max(0, _pulled - Slack);
            if (++Misses >= MaxMisses)
            {
                Lose(FishingEnd.Snapped);
                return;
            }
        }
        else
        {
            _pulled += Verdict == DefenseOutcome.Perfect ? PerfectPull : 1;
            if (Progress >= 1)
            {
                Stage = FishingStage.Landed;
                return;
            }
        }

        Stroke = NextStroke();
    }

    /// <summary>Le rythme change à chaque geste : on regarde l'anneau, on ne compte pas dans sa tête.</summary>
    private FishingStroke NextStroke()
    {
        double pace = 1.35 - (0.42 * Fish.Kind.Strength), sway = _random.Next(82, 119) / 100.0;
        _rest = _random.Next(45, 95) / 100.0;
        return new FishingStroke((Stroke?.Number ?? 0) + 1, Math.Max(0.62, pace * sway), _window, _window / 3);
    }

    private void Lose(FishingEnd why) => (Stage, End) = (FishingStage.Lost, why);
}
