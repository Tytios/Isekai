using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Isekai.Simulation.Common;
using Isekai.Simulation.World;

namespace Isekai.Simulation.Town;

/// <summary>Une fête par saison, le quatrième jour : elle se déduit de l'heure, comme le temps qu'il fait.</summary>
public static class FestivalClock
{
    /// <summary>Jour de la fête dans la saison (0 : le premier).</summary>
    public const int FeastDay = 3;

    public const double From = 10;

    public const double To = 23;

    /// <summary>Ceux qui ont une échoppe ne la ferment qu'à cette heure.</summary>
    public const double WorkersFrom = 17;

    /// <summary>Lieu où l'on se retrouve.</summary>
    public const string Place = "feast";

    public static bool IsFeastDay(int day) => day >= 0 && day % WeatherClock.SeasonDays == FeastDay;

    public static bool IsOn(int day, double hour) => IsFeastDay(day) && hour >= From && hour < To;

    /// <summary>Jours avant la prochaine fête (0 : aujourd'hui).</summary>
    public static int DaysUntil(int day) => (FeastDay - (day % WeatherClock.SeasonDays) + WeatherClock.SeasonDays) % WeatherClock.SeasonDays;

    /// <summary>
    /// Ce que fait un habitant pendant la fête : il rejoint la place, sauf s'il dort, s'il garde la porte ou s'il
    /// sert à la guilde. Les marchands ferment en fin d'après-midi : on doit pouvoir faire ses courses.
    /// </summary>
    /// <param name="now">Ce que dit son emploi du temps.</param>
    /// <param name="hour">Heure.</param>
    /// <param name="works">Il tient une échoppe, ou un métier où l'on a besoin de lui.</param>
    public static ScheduleEntry? During(ScheduleEntry? now, double hour, bool works)
        => now is null || hour < (works ? WorkersFrom : From) || hour >= To || now.Place is Routine.Bed or "guild" or "gate" || now.Place.StartsWith(Place, StringComparison.Ordinal)
            ? now
            : new ScheduleEntry(now.FromHour, "fait la fête", Place);
}

/// <summary>Ce que le héros a fait à la fête du jour.</summary>
public sealed record FestivalSave
{
    public int Day { get; init; } = -1;

    public int Tries { get; init; }

    public int Best { get; init; }

    public bool Won { get; init; }

    /// <summary>Ce qu'il a déjà acheté au marchand de passage.</summary>
    public Dictionary<string, int> Bought { get; init; } = new();
}

/// <summary>Le balancement du viseur au jeu d'adresse d'une fête.</summary>
/// <param name="Speed">Vitesse, en radians par seconde.</param>
/// <param name="Across">Allers-retours de gauche à droite.</param>
/// <param name="Down">Allers-retours de haut en bas.</param>
/// <param name="Hurry">De combien chaque essai va plus vite que le précédent.</param>
public sealed record FairRules(double Speed, int Across, int Down, double Hurry = 0.12);

/// <summary>
/// Le jeu d'adresse des fêtes : un viseur se balance autour d'une cible, on lâche au bon moment, cinq fois. Son chemin
/// est écrit d'avance et repasse toujours par le centre : c'est l'œil et la patience qui comptent, pas la chance.
/// </summary>
public sealed class FairGame
{
    public const int Throws = 5;

    /// <summary>Bords des cercles de la cible (rayon 1) et ce qu'ils valent.</summary>
    public static readonly IReadOnlyList<(double Radius, int Points)> Rings = new[] { (0.12, 10), (0.28, 7), (0.50, 4), (0.78, 2), (0.96, 1) };

    private readonly double[] _starts;
    private readonly List<(Vector2 At, int Points)> _hits = new();

    public FairGame(FairRules rules, int seed, int day, int attempt)
    {
        Rules = rules;
        SeededRandom random = Draw.For(seed, "fair", day, attempt);
        // On part du quart le plus éloigné : jamais au centre dès la première seconde.
        _starts = Enumerable.Range(0, Throws).Select(_ => (random.Next(20, 80) / 100.0 * Math.PI) + (random.Next(0, 2) * Math.PI)).ToArray();
    }

    public FairRules Rules { get; }

    public IReadOnlyList<(Vector2 At, int Points)> Hits => _hits;

    public int Total => _hits.Sum(h => h.Points);

    public bool IsOver => _hits.Count >= Throws;

    /// <summary>Où est le viseur, tant de secondes après le début de cet essai.</summary>
    public Vector2 Aim(double seconds)
    {
        double turn = _starts[Math.Min(_hits.Count, Throws - 1)] + (seconds * Rules.Speed * (1 + (Rules.Hurry * _hits.Count)));
        return new Vector2((float)Math.Sin(turn * Rules.Across), (float)(0.85 * Math.Sin(turn * Rules.Down)));
    }

    /// <summary>On lâche ; renvoie les points.</summary>
    public int Throw(double seconds)
    {
        if (IsOver)
        {
            return 0;
        }

        Vector2 at = Aim(seconds);
        int points = PointsAt(at);
        _hits.Add((at, points));
        return points;
    }

    public static int PointsAt(Vector2 at) => Rings.Where(r => at.Length() <= r.Radius).Select(r => r.Points).FirstOrDefault();

    /// <summary>Le score à battre pour gagner, le même toute la journée : celui du meilleur du village.</summary>
    public static int ScoreToBeat(int seed, int day) => Draw.For(seed, "fair-best", day).Next(26, 35);
}
