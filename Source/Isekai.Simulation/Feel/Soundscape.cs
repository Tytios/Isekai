using System;
using Isekai.Simulation.World;

namespace Isekai.Simulation.Feel;

/// <summary>Ce qui entoure le héros, pour savoir ce qu'il entend.</summary>
/// <param name="Hour">Heure du monde (0 à 24).</param>
/// <param name="Weather">Le temps qu'il fait dehors, et la saison.</param>
public readonly record struct Surroundings(double Hour, Weather Weather)
{
    /// <summary>Part de bois alentour, de 0 (plaine) à 1 (forêt).</summary>
    public float Trees { get; init; }

    /// <summary>Proximité de l'eau, de 0 (loin) à 1 (sur la rive).</summary>
    public float Water { get; init; }

    /// <summary>Neige au sol, de 0 à 1 : elle étouffe tout.</summary>
    public float Snow { get; init; }

    /// <summary>Danger tout proche, de 0 à 1 : les petites bêtes se taisent.</summary>
    public float Danger { get; init; }

    public bool Village { get; init; }

    /// <summary>Sous un toit : la nature n'est plus qu'un fond.</summary>
    public bool Indoors { get; init; }

    public bool Underground { get; init; }

    public bool Fighting { get; init; }
}

/// <summary>Force de chaque fond sonore, de 0 (absent) à 1.</summary>
public readonly record struct Ambience(float Birds, float Crickets, float Cicadas, float Leaves, float Water, float Cave);

/// <summary>
/// Ce qu'on entend du monde (notes de conception §5.5). Les oiseaux saluent l'aube, les grillons prennent la nuit, la
/// pluie fait taire tout le monde, et un silence soudain dit qu'une bête rôde.
/// </summary>
public static class Soundscape
{
    private const double LapEvery = 47;
    private const double LapFor = 14;

    /// <summary>
    /// Le clapot d'une eau calme : il monte, retombe, puis laisse un long silence. Un bruit d'eau continu au bord de
    /// chaque lac fatigue l'oreille au bout d'une minute.
    /// </summary>
    /// <param name="seconds">Temps écoulé.</param>
    /// <returns>Force, de 0 (silence) à 1.</returns>
    public static float Lapping(double seconds)
    {
        double at = seconds % LapEvery;
        return at >= LapFor ? 0f : (float)Math.Pow(Math.Sin(Math.PI * at / LapFor), 2);
    }

    /// <summary>Ce qui passe à travers un mur.</summary>
    private const float ThroughWalls = 0.22f;

    public static Ambience Of(Surroundings around)
    {
        if (around.Underground)
        {
            return new Ambience(0f, 0f, 0f, 0f, 0f, around.Fighting ? 0.5f : 1f);
        }

        Weather weather = around.Weather;
        float shelter = around.Indoors ? ThroughWalls : 1f;
        float storm = weather.Kind switch { WeatherKind.Storm => 1f, WeatherKind.Rain or WeatherKind.Snow => 0.85f, WeatherKind.Fog => 0.5f, _ => 0f } * Math.Clamp(weather.Strength, 0f, 1f);
        // Les bêtes se taisent sous l'averse, pendant un combat, et quand quelque chose rôde.
        float life = shelter * (1f - storm) * (1f - Math.Clamp(around.Danger, 0f, 1f)) * (around.Fighting ? 0f : 1f);
        float wind = weather.Kind == WeatherKind.Storm ? 0.45f * weather.Strength : weather.Season == Season.Autumn ? 0.12f : 0f;
        return new Ambience(
            Birds: life * Singing(around.Hour) * SeasonOfBirds(weather.Season) * (0.45f + (0.55f * Math.Clamp(around.Trees * 1.6f, 0f, 1f))) * (around.Village ? 0.7f : 1f),
            Crickets: life * Between(around.Hour, 19.5, 21.5, 3.5, 5.5) * SeasonOfCrickets(weather.Season) * (1f - (0.5f * around.Trees)),
            Cicadas: life * Between(around.Hour, 10, 12, 17, 19) * (weather.Season == Season.Summer ? 0.8f : 0f) * (around.Village ? 0.5f : 1f),
            Leaves: shelter * Math.Clamp((0.18f + (0.62f * around.Trees) + wind) * (weather.Season == Season.Winter ? 0.6f : 1f), 0f, 1f) * (around.Fighting ? 0.7f : 1f),
            Water: shelter * around.Water * (1f - (0.5f * around.Snow)) * (around.Fighting ? 0.6f : 1f),
            Cave: 0f);
    }

    /// <summary>Le chant des oiseaux au fil du jour : un chœur à l'aube, une rumeur l'après-midi, un adieu le soir.</summary>
    private static float Singing(double hour)
        => Math.Max(Between(hour, 4.5, 6, 8, 10), Math.Max(0.45f * Between(hour, 6, 8, 18, 20), 0.75f * Between(hour, 17, 18.5, 19.5, 20.5)));

    private static float SeasonOfBirds(Season season) => season switch { Season.Spring => 1f, Season.Summer => 0.75f, Season.Autumn => 0.45f, _ => 0.12f };

    private static float SeasonOfCrickets(Season season) => season switch { Season.Spring => 0.55f, Season.Summer => 1f, Season.Autumn => 0.4f, _ => 0f };

    /// <summary>Monte de <paramref name="rise"/> à <paramref name="full"/>, redescend de <paramref name="fade"/> à <paramref name="gone"/> (peut passer minuit).</summary>
    private static float Between(double hour, double rise, double full, double fade, double gone)
    {
        double at = Since(rise, hour), up = Since(rise, full), down = Since(rise, fade), end = Since(rise, gone);
        return at >= end ? 0f : at < up ? (float)(at / up) : at <= down ? 1f : (float)((end - at) / (end - down));
    }

    private static double Since(double from, double hour) => ((hour - from) % 24 + 24) % 24;
}
