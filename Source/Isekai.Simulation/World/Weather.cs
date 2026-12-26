using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Common;
using Isekai.Simulation.Town;

namespace Isekai.Simulation.World;

public enum Season
{
    Spring,
    Summer,
    Autumn,
    Winter,
}

public enum WeatherKind
{
    Clear,
    Rain,

    /// <summary>Brouillard ordinaire : de l'eau en suspens, rien d'autre.</summary>
    Fog,
    Storm,
    Snow,
}

/// <summary>Le temps qu'il fait, et ce qu'il change à la façon de jouer (notes de conception §5.3).</summary>
/// <param name="Kind">Pluie, brouillard…</param>
/// <param name="Strength">De 0 (à peine) à 1 (installé) : le temps vient et s'en va peu à peu.</param>
/// <param name="Season">Saison.</param>
public readonly record struct Weather(WeatherKind Kind, float Strength, Season Season)
{
    /// <summary>En dessous, on ne sent encore rien.</summary>
    private const float Felt = 0.35f;

    public bool IsFelt => Kind != WeatherKind.Clear && Strength >= Felt;

    /// <summary>Le feu ne prend plus dans l'herbe, ne court pas, et meurt dans le tour.</summary>
    public bool DampsFire => IsFelt && Kind is WeatherKind.Rain or WeatherKind.Storm or WeatherKind.Snow;

    /// <summary>Le froid fatigue : ce que coûte un effort dehors (1 : comme d'habitude).</summary>
    public float Effort => IsFelt && Kind == WeatherKind.Snow ? 1.5f : Season == Season.Winter ? 1.2f : 1f;

    /// <summary>Part de la vue qui reste à qui guette.</summary>
    public float Sight => Fade(Kind switch { WeatherKind.Fog => 0.5f, WeatherKind.Storm => 0.75f, WeatherKind.Snow => 0.75f, WeatherKind.Rain => 0.9f, _ => 1f });

    /// <summary>Part de l'ouïe : la pluie couvre les pas, le tonnerre davantage.</summary>
    public float Hearing => Fade(Kind switch { WeatherKind.Storm => 0.4f, WeatherKind.Rain => 0.65f, WeatherKind.Snow => 0.75f, _ => 1f });

    /// <summary>Part du flair : l'eau lave les traces.</summary>
    public float Smell => Fade(Kind switch { WeatherKind.Storm => 0.5f, WeatherKind.Rain => 0.6f, WeatherKind.Snow => 0.8f, _ => 1f });

    /// <summary>Les sens d'une bête par ce temps.</summary>
    public Senses Dull(Senses senses) => senses with { SightRange = senses.SightRange * Sight, HearingRange = senses.HearingRange * Hearing, SmellRange = senses.SmellRange * Smell };

    private float Fade(float full) => 1f + ((full - 1f) * Math.Clamp(Strength, 0f, 1f));
}

/// <summary>
/// Le calendrier et le ciel. Tout se déduit de la graine du monde et de l'heure : rien à sauvegarder, rien à envoyer,
/// et ce qu'un habitant annonce pour demain arrive vraiment.
/// </summary>
public static class WeatherClock
{
    /// <summary>Jours par saison : on en voit plusieurs dans une même partie.</summary>
    public const int SeasonDays = 7;

    /// <summary>Le ciel peut changer toutes les six heures.</summary>
    public const double SlotHours = 6;

    /// <summary>Heures que met un temps pour s'installer, et pour s'en aller.</summary>
    private const double TurnHours = 1;

    /// <summary>Le premier jour est beau : on apprend à marcher avant d'apprendre à marcher sous la pluie.</summary>
    private const int CalmSlots = 6;

    private const double SlotsPerDay = 24 / SlotHours;

    /// <summary>Chances sur cent, saison par saison : pluie, brouillard, orage, neige.</summary>
    private static readonly IReadOnlyDictionary<Season, (int Rain, int Fog, int Storm, int Snow)> Odds = new Dictionary<Season, (int, int, int, int)>
    {
        [Season.Spring] = (26, 14, 5, 0),
        [Season.Summer] = (8, 4, 15, 0),
        [Season.Autumn] = (28, 26, 6, 0),
        [Season.Winter] = (4, 14, 0, 34),
    };

    public static Season SeasonOf(int day) => (Season)(Math.Max(0, day) / SeasonDays % 4);

    public static string NameOf(Season season) => season switch { Season.Spring => "printemps", Season.Summer => "été", Season.Autumn => "automne", _ => "hiver" };

    /// <summary>Le temps qu'il fait à ce moment de la partie.</summary>
    public static Weather At(int seed, double playSeconds)
    {
        double slots = SlotsAt(playSeconds);
        int slot = (int)Math.Floor(slots);
        WeatherKind kind = KindOf(seed, slot);
        double into = (slots - slot) * SlotHours;
        double arriving = KindOf(seed, slot - 1) == kind ? 1 : into / TurnHours;
        double leaving = KindOf(seed, slot + 1) == kind ? 1 : (SlotHours - into) / TurnHours;
        return new Weather(kind, kind == WeatherKind.Clear ? 0f : (float)Math.Clamp(Math.Min(arriving, leaving), 0, 1), SeasonOf(DayOf(slot)));
    }

    /// <summary>Le prochain temps différent d'ici une journée, et dans combien d'heures (<c>null</c> : ça ne bouge pas).</summary>
    public static (WeatherKind Kind, double Hours)? Next(int seed, double playSeconds)
    {
        double slots = SlotsAt(playSeconds);
        int slot = (int)Math.Floor(slots);
        for (int ahead = 1; ahead <= SlotsPerDay; ahead++)
        {
            if (KindOf(seed, slot + ahead) is var kind && kind != KindOf(seed, slot))
            {
                return (kind, (slot + ahead - slots) * SlotHours);
            }
        }

        return null;
    }

    /// <summary>Neige au sol, de 0 à 1 : elle monte quand il neige, et fond en un jour ou deux.</summary>
    public static float SnowOnGround(int seed, double playSeconds)
    {
        double slots = SlotsAt(playSeconds);
        int current = (int)Math.Floor(slots);
        double cover = 0;
        for (int slot = current - 8; slot <= current; slot++)
        {
            double part = slot == current ? slots - slot : 1;
            bool winter = SeasonOf(DayOf(slot)) == Season.Winter;
            cover = KindOf(seed, slot) == WeatherKind.Snow ? Math.Min(1, cover + part) : Math.Max(winter ? Math.Min(cover, 0.2) : 0, cover - (part * (winter ? 0.2 : 0.7)));
        }

        return (float)cover;
    }

    /// <summary>Le temps d'une tranche de six heures.</summary>
    private static WeatherKind KindOf(int seed, int slot)
    {
        if (slot < CalmSlots)
        {
            return WeatherKind.Clear;
        }

        (int rain, int fog, int storm, int snow) = Odds[SeasonOf(DayOf(slot))];
        int roll = Draw.For(seed, "weather", slot).Next(0, 100);
        WeatherKind kind = roll < rain ? WeatherKind.Rain : roll < rain + fog ? WeatherKind.Fog : roll < rain + fog + storm ? WeatherKind.Storm : roll < rain + fog + storm + snow ? WeatherKind.Snow : WeatherKind.Clear;
        // Le brouillard est de la nuit et du matin : le soleil de l'après-midi le lève.
        return kind == WeatherKind.Fog && slot % (int)SlotsPerDay >= 2 ? WeatherKind.Clear : kind;
    }

    private static int DayOf(int slot) => (int)Math.Floor(slot / SlotsPerDay);

    private static double SlotsAt(double playSeconds) => ((DayClock.StartHour / 24.0) + (playSeconds / DayClock.DayLengthSeconds)) * SlotsPerDay;
}
