using System;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Simulation.Common;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>
/// Météo et saisons (notes de conception §5.3) : le ciel se déduit de la graine et de l'heure, comme chez l'ami qui
/// joue avec nous. Dehors seulement : sous un toit ou sous terre, il ne change rien.
/// </summary>
public partial class WorldController
{
    private WeatherView _weatherView = null!;
    private Weather? _weatherOverride;
    private bool _weatherFelt;

    private Weather Sky => _calledSky ?? _weatherOverride ?? WeatherClock.At(Seed, PlaySeconds);

    /// <summary>Le temps là où est le héros : rien, à l'abri.</summary>
    private Weather Weather => InDen || Indoors ? default : Sky;

    private void SetUpWeather()
    {
        _weatherView = new WeatherView { Name = "Weather" };
        AddChild(_weatherView);
        // « --weather=rain », « --season=winter » : temps figé (captures d'écran, essais).
        WeatherKind? kind = Forced<WeatherKind>("--weather=");
        Season? season = Forced<Season>("--season=");
        if (kind is not null || season is not null)
        {
            _weatherOverride = new Weather(kind ?? WeatherKind.Clear, kind is null or WeatherKind.Clear ? 0f : 1f, season ?? (kind == WeatherKind.Snow ? Season.Winter : Season.Spring));
        }

        static T? Forced<T>(string prefix)
            where T : struct, Enum
            => OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith(prefix, StringComparison.Ordinal)) is { } arg && Enum.TryParse(arg[prefix.Length..], ignoreCase: true, out T value) ? value : null;
    }

    private void TickWeather(float delta)
    {
        Weather sky = Sky;
        bool outside = !InDen && !Indoors;
        _weatherView.Show(sky, Camera, outside, InDen, delta);
        _atmosphere.SetWeather(outside ? sky : default, _weatherView.Flash);
        float snow = _weatherOverride is { } fixedSky ? (fixedSky.Kind == WeatherKind.Snow ? 1f : 0f) : WeatherClock.SnowOnGround(Seed, PlaySeconds);
        // La veillée des Neiges sans neige, personne ne la comprendrait.
        snow = FeastToday is { Season: Season.Winter } ? Mathf.Max(snow, 0.8f) : snow;
        float wet = sky.Kind is WeatherKind.Rain or WeatherKind.Storm ? sky.Strength : 0f;
        Grid.SetSeason(sky.Season, snow, wet);
        _settlements.ForEach(s => s.Hamlet?.ShowSnow(Grid.SnowCap));
        _arenaGrid?.SetSeason(InDen ? Season.Spring : sky.Season, InDen ? 0f : snow, InDen ? 0f : wet);
        if (sky.IsFelt != _weatherFelt)
        {
            _weatherFelt = sky.IsFelt;
            Log.Info(LogCategory, $"Temps : {sky.Kind}, {WeatherClock.NameOf(sky.Season)}.");
            RefreshExplorationHud();
        }
    }

    /// <summary>Le temps et ce qu'il change, pour l'écran d'exploration. Rien à dire d'une belle journée.</summary>
    private string WeatherText()
    {
        Weather now = Weather;
        return !now.IsFelt ? now.Effort > 1f ? "FROID : l'effort fatigue davantage" : string.Empty : now.Kind switch
        {
            WeatherKind.Rain => "PLUIE : on t'entend et te flaire moins,\nle feu ne court pas",
            WeatherKind.Storm => "ORAGE : le tonnerre couvre tes pas,\nle feu ne court pas",
            WeatherKind.Fog => "BROUILLARD : on te voit de deux fois moins loin",
            _ => "NEIGE : le froid te fatigue bien plus vite,\nle feu ne court pas",
        };
    }

    /// <summary>Un habitant parle du temps, une fois sur trois : de celui qui vient, et il ne se trompe pas.</summary>
    private string? WeatherTalk(Villager villager)
    {
        if (Catalog.Talk is not { } talk || _weatherOverride is not null || Draw.For(Seed, "talk-" + villager.Data.Id, Today).Next(0, 3) != 0
            || WeatherClock.Next(Seed, PlaySeconds) is not { } next)
        {
            return null;
        }

        string[] lines = next.Kind switch { WeatherKind.Rain => talk.RainComing, WeatherKind.Storm => talk.StormComing, WeatherKind.Fog => talk.FogComing, WeatherKind.Snow => talk.SnowComing, _ => talk.ClearComing };
        string when = Soon(next.Hours);
        return lines.Length == 0 ? null : lines[villager.Index % lines.Length].Replace("« {quand}", "« " + char.ToUpperInvariant(when[0]) + when[1..]).Replace("{quand}", when);
    }

    private static string Soon(double hours) => hours < 2 ? "tout de suite" : hours < 7 ? "d'ici quelques heures" : hours < 13 ? "d'ici une demi-journée" : "demain à cette heure";
}
