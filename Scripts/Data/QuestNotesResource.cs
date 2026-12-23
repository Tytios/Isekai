using Godot;
using Isekai.Simulation.Town;

namespace Isekai.Data;

/// <summary>
/// Les mots laissés sur les papiers revenus d'une quête ratée, et les petites annonces du tableau
/// (notes de conception §10.6), éditables dans <c>Data/quest_notes.tres</c>.
/// </summary>
/// <remarks>Dans les textes : <c>{groupe}</c>, <c>{n}</c> partis, <c>{reste}</c> revenus.</remarks>
[GlobalClass]
public partial class QuestNotesResource : Resource
{
    /// <summary>Noms des groupes qui fréquentent le tableau.</summary>
    [Export]
    public string[] Groups { get; set; } = System.Array.Empty<string>();

    [Export(PropertyHint.MultilineText)]
    public string[] Wounded { get; set; } = System.Array.Empty<string>();

    [Export(PropertyHint.MultilineText)]
    public string[] Bereaved { get; set; } = System.Array.Empty<string>();

    [Export(PropertyHint.MultilineText)]
    public string[] Lost { get; set; } = System.Array.Empty<string>();

    [Export(PropertyHint.MultilineText)]
    public string[] GivenUp { get; set; } = System.Array.Empty<string>();

    [Export(PropertyHint.MultilineText)]
    public string[] HeroFell { get; set; } = System.Array.Empty<string>();

    /// <summary>Petites annonces sans rapport avec les quêtes ; elles restent au tableau.</summary>
    [Export(PropertyHint.MultilineText)]
    public string[] SmallAds { get; set; } = System.Array.Empty<string>();

    public string GroupName(int seed) => Pick(Groups, seed, "Un groupe");

    /// <summary>Le mot laissé sur un papier marqué ; toujours le même pour une même marque.</summary>
    public string NoteFor(QuestMark mark)
    {
        string[] notes = mark.Fate switch
        {
            QuestFate.Wounded => Wounded,
            QuestFate.Bereaved => Bereaved,
            QuestFate.Lost => Lost,
            QuestFate.GivenUp => GivenUp,
            _ => HeroFell,
        };
        return Pick(notes, mark.Seed / 7, "À refaire.")
            .Replace("{groupe}", GroupName(mark.Seed), System.StringComparison.Ordinal)
            .Replace("{n}", Number(mark.Size), System.StringComparison.Ordinal)
            .Replace("{reste}", Number(mark.Survivors), System.StringComparison.Ordinal);
    }

    private static string Pick(string[] from, int seed, string none) => from.Length == 0 ? none : from[Mathf.PosMod(seed, from.Length)];

    private static string Number(int n) => n switch { 1 => "un", 2 => "deux", 3 => "trois", 4 => "quatre", _ => n.ToString(System.Globalization.CultureInfo.InvariantCulture) };
}
