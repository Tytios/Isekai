using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Common;

namespace Isekai.Simulation.Town;

/// <summary>
/// L'heure du monde (§11 : routines des PNJ). Une journée dure <see cref="DayLengthSeconds"/>
/// secondes de jeu ; la partie commence à <see cref="StartHour"/> heures.
/// </summary>
public static class DayClock
{
    public const double DayLengthSeconds = 1200;

    public const double StartHour = 8;

    /// <summary>Heure du jour (0 à 24, non compris) après ce temps de jeu.</summary>
    public static double Hour(double playSeconds)
    {
        double hour = (StartHour + playSeconds / DayLengthSeconds * 24.0) % 24.0;
        return hour < 0 ? hour + 24.0 : hour;
    }

    /// <summary>Numéro du jour (0 : le premier) ; il change à minuit.</summary>
    public static int Day(double playSeconds) => (int)Math.Floor((StartHour / 24.0) + (playSeconds / DayLengthSeconds));

    /// <summary>La nuit : de 21 h à 6 h.</summary>
    public static bool IsNight(double hour) => hour >= 21 || hour < 6;

    public static string Format(double hour) => $"{(int)hour} h {(int)((hour - Math.Floor(hour)) * 60):00}";
}

/// <summary>Une étape de l'emploi du temps d'un habitant : à partir de telle heure, il fait ceci, à cet endroit.</summary>
/// <param name="FromHour">Heure de début (0 à 23).</param>
/// <param name="Activity">Ce qu'il fait (« tient son étal »).</param>
/// <param name="Place">Où (« market », « tavern », « well », « square », « home » : chez lui, « bed » : chez lui, il dort).</param>
public sealed record ScheduleEntry(int FromHour, string Activity, string Place);

public static class Routine
{
    /// <summary>Chez lui, éveillé.</summary>
    public const string Home = "home";

    /// <summary>Chez lui, au lit.</summary>
    public const string Bed = "bed";

    /// <summary>Est-il chez lui, éveillé ou non ?</summary>
    public static bool IsHome(string? place) => place is Home or Bed;

    /// <summary>
    /// Entre-t-on dans cette maison ? Au hameau, on ne ferme pas à clé : on entre même en l'absence des gens. On ne
    /// réveille personne, en revanche, sauf chez soi.
    /// </summary>
    /// <param name="places">Où se trouve en ce moment chacun de ses habitants.</param>
    /// <param name="ownHouse">C'est la maison du héros.</param>
    public static bool MayEnter(IEnumerable<string?> places, bool ownHouse) => ownHouse || places.All(p => p != Bed);

    /// <summary>
    /// L'étape en cours : la dernière commencée avant <paramref name="hour"/>. Avant la première
    /// étape du jour, c'est la dernière de la veille qui continue (la nuit).
    /// </summary>
    public static ScheduleEntry? Current(IReadOnlyList<ScheduleEntry> schedule, double hour)
    {
        if (schedule.Count == 0)
        {
            return null;
        }

        var ordered = schedule.OrderBy(e => e.FromHour).ToList();
        return ordered.LastOrDefault(e => e.FromHour <= hour) ?? ordered[^1];
    }
}

/// <summary>
/// Une réplique écrite à la main (§11), avec ses conditions : rang du joueur, lieu où se trouve
/// le PNJ, quête en cours, nuit ou jour.
/// </summary>
/// <param name="Text">La réplique.</param>
/// <param name="MinRank">Rang minimal du joueur (0 = F).</param>
/// <param name="MaxRank">Rang maximal du joueur.</param>
/// <param name="Place">Seulement quand le PNJ est à cet endroit (vide : partout).</param>
/// <param name="QuestId">Seulement quand le joueur mène cette quête (vide : toujours).</param>
/// <param name="Night">Seulement la nuit (<c>true</c>), le jour (<c>false</c>), ou toujours (<c>null</c>).</param>
public sealed record DialogueLine(string Text, int MinRank = 0, int MaxRank = 99, string Place = "", string QuestId = "", bool? Night = null);

/// <summary>Ce que sait le PNJ au moment où on lui parle.</summary>
public sealed record DialogueContext(int Rank, string Place, IReadOnlySet<string> ActiveQuests, bool IsNight);

public static class Dialogue
{
    /// <summary>
    /// Choisit une réplique parmi celles dont les conditions sont remplies. Les répliques les plus
    /// précises (liées à une quête, puis à un lieu, puis à la nuit) passent avant les répliques générales.
    /// </summary>
    public static DialogueLine? Pick(IReadOnlyList<DialogueLine> lines, DialogueContext context, IRandom random)
    {
        var fitting = lines.Where(l => Fits(l, context)).ToList();
        if (fitting.Count == 0)
        {
            return null;
        }

        int best = fitting.Max(Specificity);
        var top = fitting.Where(l => Specificity(l) == best).ToList();
        return top[random.Next(0, top.Count)];
    }

    private static bool Fits(DialogueLine line, DialogueContext context)
        => context.Rank >= line.MinRank
            && context.Rank <= line.MaxRank
            && (line.Place.Length == 0 || line.Place == context.Place)
            && (line.QuestId.Length == 0 || context.ActiveQuests.Contains(line.QuestId))
            && (line.Night is null || line.Night == context.IsNight);

    private static int Specificity(DialogueLine line) => (line.QuestId.Length > 0 ? 4 : 0) + (line.Place.Length > 0 ? 2 : 0) + (line.Night is not null ? 1 : 0);
}
