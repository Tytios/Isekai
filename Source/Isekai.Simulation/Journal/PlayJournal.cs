using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;

namespace Isekai.Simulation.Journal;

/// <summary>Ce qui mérite une ligne dans le journal de partie.</summary>
public enum NoteKind
{
    /// <summary>Le jeu s'ouvre, ou se ferme.</summary>
    Session,

    /// <summary>Une étape de la formation ou des premiers jours.</summary>
    Step,
    Fight,

    /// <summary>Niveau, compétence, carte apprise ou transformée.</summary>
    Growth,
    Craft,

    /// <summary>Descendre, remonter, prendre un passage de côté.</summary>
    Dungeon,

    /// <summary>Une pièce rare trouvée.</summary>
    Rare,

    /// <summary>Un fait dont on parlera : quête rendue, ruine fouillée, chute…</summary>
    Deed,
}

/// <summary>Un combat, tel qu'il s'est passé.</summary>
/// <param name="Outcome">« victoire », « défaite » ou « fuite ».</param>
/// <param name="Place">Le terrain.</param>
/// <param name="Goal">Son but, s'il en avait un.</param>
/// <param name="FoeLevel">Niveau de l'ennemi le plus fort.</param>
/// <param name="Rounds">Tours joués.</param>
/// <param name="Seconds">Durée réelle, préparation comprise.</param>
/// <param name="HpBefore">PV en y entrant.</param>
/// <param name="HpAfter">PV en en sortant.</param>
/// <param name="HpMax">PV au plus.</param>
/// <param name="Swaps">Changements d'arme.</param>
/// <param name="Played">Cartes jouées, et combien de fois.</param>
/// <param name="Deck">Cartes emportées.</param>
public sealed record FightNote(string Outcome, string Place, string? Goal, int FoeLevel, int Rounds, double Seconds, int HpBefore, int HpAfter, int HpMax, int Swaps, SortedDictionary<string, int> Played, List<string> Deck);

/// <summary>Une ligne du journal.</summary>
/// <param name="At">Secondes de jeu réelles depuis le tout début de la partie.</param>
/// <param name="Kind">Sa nature.</param>
/// <param name="What">Ce qui s'est passé, en clair.</param>
/// <param name="Level">Niveau du héros à ce moment.</param>
/// <param name="Fight">Le détail, pour un combat.</param>
public sealed record JournalNote(double At, NoteKind Kind, string What, int Level, FightNote? Fight = null);

/// <summary>
/// Le journal de partie : ce que l'auteur vit vraiment en jouant, pour régler le rythme sur du concret plutôt que sur des
/// combats automatiques. Il reste sur l'ordinateur ; rien n'est envoyé nulle part.
/// </summary>
/// <remarks>Une ligne par fait, écrite au fur et à mesure : une fermeture brutale n'en perd aucune.</remarks>
public static class PlayJournal
{
    public const string Win = "victoire";
    public const string Loss = "défaite";
    public const string Flight = "fuite";

    /// <summary>Sans rien de notable pendant ce temps, on le signale : c'est là qu'on s'ennuie, ou qu'on se perd.</summary>
    public const double LongSilence = 240;

    private static readonly JsonSerializerOptions Options = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
    };

    public static string Write(JournalNote note) => JsonSerializer.Serialize(note, Options);

    /// <summary>Relit un journal. Une ligne coupée ou d'une autre version est passée.</summary>
    public static List<JournalNote> Read(IEnumerable<string> lines)
    {
        var notes = new List<JournalNote>();
        foreach (string line in lines.Where(l => l.Length > 0))
        {
            try
            {
                if (JsonSerializer.Deserialize<JournalNote>(line, Options) is { } note)
                {
                    notes.Add(note);
                }
            }
            catch (JsonException)
            {
                // Le jeu s'est arrêté au milieu d'une ligne.
            }
        }

        return notes;
    }

    /// <summary>Le résumé à lire : le temps de chaque étape, les combats, ce qui n'a jamais servi.</summary>
    public static string Report(IReadOnlyList<JournalNote> notes)
    {
        var text = new StringBuilder();
        void Line(string line = "") => text.Append(line).Append('\n');
        void Title(string title)
        {
            Line();
            Line(title.ToUpperInvariant());
        }

        List<JournalNote> fights = notes.Where(n => n.Fight is not null).ToList();
        Line("JOURNAL DE PARTIE");
        Line($"{Clock(notes.Count == 0 ? 0 : notes.Max(n => n.At))} de jeu, niveau {(notes.Count == 0 ? 1 : notes[^1].Level)}, {Count(notes.Count(n => n.Kind == NoteKind.Session && n.What == Opened), "séance")}, {Count(fights.Count, "combat")}.");

        List<JournalNote> steps = notes.Where(n => n.Kind == NoteKind.Step).ToList();
        if (steps.Count > 0)
        {
            Title("Premières étapes");
            double before = 0;
            foreach (JournalNote step in steps)
            {
                Line($"  {Clock(step.At),8}  (+{Clock(step.At - before)})  {step.What}");
                before = step.At;
            }
        }

        if (fights.Count > 0)
        {
            Title("Combats");
            Line($"  {Count(Of(Win), Win)}, {Count(Of(Loss), Loss)}, {Count(Of(Flight), Flight)}.");
            Line($"  En moyenne : {Number(fights.Average(f => f.Fight!.Rounds))} tours, {Clock(fights.Average(f => f.Fight!.Seconds))}, {Number(fights.Average(Lost))} % des PV perdus.");
            Line($"  Part du temps passée à se battre : {Number(100 * fights.Sum(f => f.Fight!.Seconds) / Math.Max(1, notes.Max(n => n.At)))} %.");
            Line($"  Changements d'arme : {fights.Sum(f => f.Fight!.Swaps)}.");
            Line();
            foreach (IGrouping<string, JournalNote> foes in fights.GroupBy(f => f.What).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal))
            {
                Line($"  {foes.Count(),3} × {foes.Key} : {foes.Count(f => f.Fight!.Outcome == Win)} gagné(s), {Number(foes.Average(f => f.Fight!.Rounds))} tours, {Clock(foes.Average(f => f.Fight!.Seconds))}, {Number(foes.Average(Lost))} % des PV");
            }

            List<JournalNote> hard = fights.Where(f => f.Fight!.Outcome != Win).ToList();
            if (hard.Count > 0)
            {
                Title("Défaites et fuites");
                foreach (JournalNote f in hard)
                {
                    Line($"  {Clock(f.At),8}  {f.Fight!.Outcome} : {f.What} (niv. {f.Fight.FoeLevel}), héros niv. {f.Level}, {f.Fight.HpBefore}/{f.Fight.HpMax} PV en entrant, {f.Fight.Rounds} tours, {f.Fight.Place}{(f.Fight.Goal is { } goal ? $", but : {goal}" : string.Empty)}");
                }
            }

            Title("Cartes");
            var played = fights.SelectMany(f => f.Fight!.Played).GroupBy(p => p.Key).ToDictionary(g => g.Key, g => g.Sum(p => p.Value));
            var carried = fights.SelectMany(f => f.Fight!.Deck.Distinct()).GroupBy(c => c).ToDictionary(g => g.Key, g => g.Count());
            foreach ((string card, int times) in played.OrderByDescending(p => p.Value).ThenBy(p => p.Key, StringComparer.Ordinal))
            {
                Line($"  {times,4} × {card}{(carried.TryGetValue(card, out int with) ? $"  ({Number(times / (double)with)} par combat où elle était là)" : string.Empty)}");
            }

            List<string> idle = carried.Keys.Where(c => !played.ContainsKey(c)).OrderBy(c => c, StringComparer.Ordinal).ToList();
            Line($"  Emportées, jamais jouées : {(idle.Count == 0 ? "aucune" : string.Join(", ", idle.Select(c => $"{c} ({carried[c]} combats)")))}.");
        }

        foreach ((string title, NoteKind kind) in new[] { ("Progression", NoteKind.Growth), ("Donjons", NoteKind.Dungeon), ("Pièces rares", NoteKind.Rare), ("Fabrication", NoteKind.Craft), ("Ce dont on parlera", NoteKind.Deed) })
        {
            List<JournalNote> some = notes.Where(n => n.Kind == kind).ToList();
            if (some.Count == 0)
            {
                continue;
            }

            Title(title);
            if (kind == NoteKind.Craft)
            {
                some.GroupBy(n => n.What).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).ToList().ForEach(g => Line($"  {g.Count(),3} × {g.Key}"));
                continue;
            }

            some.ForEach(n => Line($"  {Clock(n.At),8}  {n.What}"));
        }

        // Un combat s'écrit à sa fin : sa durée n'est pas du silence.
        List<(JournalNote From, JournalNote To, double Gap)> quiet = notes.Zip(notes.Skip(1), (a, b) => (a, b, b.At - a.At - (b.Fight?.Seconds ?? 0))).Where(g => g.Item3 >= LongSilence).OrderByDescending(g => g.Item3).Take(8).ToList();
        if (quiet.Count > 0)
        {
            Title("Longs moments sans rien de notable");
            quiet.ForEach(g => Line($"  {Clock(g.Gap)}, à partir de {Clock(g.From.At)} : entre « {g.From.What} » et « {g.To.What} »"));
        }

        return text.ToString();

        int Of(string outcome) => fights.Count(f => f.Fight!.Outcome == outcome);
        static double Lost(JournalNote f) => 100.0 * Math.Max(0, f.Fight!.HpBefore - f.Fight.HpAfter) / Math.Max(1, f.Fight.HpMax);
    }

    /// <summary>Ce que dit la ligne d'ouverture d'une séance.</summary>
    public const string Opened = "Début de séance";

    private static string Count(int n, string noun) => $"{n} {noun}{(n > 1 ? "s" : string.Empty)}";

    private static string Number(double value) => value.ToString(value < 10 ? "0.0" : "0", CultureInfo.GetCultureInfo("fr-FR"));

    /// <summary>« 4 min 05 », « 1 h 12 ».</summary>
    public static string Clock(double seconds)
    {
        var time = TimeSpan.FromSeconds(Math.Max(0, Math.Round(seconds)));
        return time.TotalHours >= 1 ? $"{(int)time.TotalHours} h {time.Minutes:00}" : time.TotalMinutes >= 1 ? $"{time.Minutes} min {time.Seconds:00}" : $"{time.Seconds} s";
    }
}
