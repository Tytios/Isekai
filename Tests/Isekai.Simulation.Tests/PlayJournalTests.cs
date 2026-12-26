using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Journal;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>Le journal de partie : rien ne se perd, et le résumé dit ce qui compte.</summary>
public class PlayJournalTests
{
    private static JournalNote Fight(double at, string foes, string outcome, int after, params string[] played)
        => new(at, NoteKind.Fight, foes, 2, new FightNote(outcome, "Plaine", null, 3, 4, 60, 30, after, 40, 1, new SortedDictionary<string, int>(played.GroupBy(c => c).ToDictionary(g => g.Key, g => g.Count())), new List<string> { "Taille", "Garde" }));

    private static readonly List<JournalNote> Notes = new()
    {
        new(0, NoteKind.Session, PlayJournal.Opened, 1),
        new(90, NoteKind.Step, "Formation finie", 1),
        Fight(160, "Loup maigre", PlayJournal.Win, 20, "Taille", "Taille"),
        new(1000, NoteKind.Step, "Première chasse", 2),
        Fight(1100, "Maraudeur ×2", PlayJournal.Loss, 0, "Taille"),
        new(1200, NoteKind.Rare, "Bottes du messager", 2),
    };

    [Fact]
    public void Notes_SurviveTheFile_AndABrokenLineCostsOnlyItself()
    {
        List<string> lines = Notes.Select(PlayJournal.Write).ToList();
        Assert.All(lines, l => Assert.DoesNotContain('\n', l));
        Assert.Contains("Première", lines[3]);
        lines.Insert(3, "{\"At\":12,\"Ki");
        Assert.Equal(lines.Where((_, i) => i != 3), PlayJournal.Read(lines).Select(PlayJournal.Write));
    }

    [Fact]
    public void Report_TellsPace_Defeats_AndCardsLeftAside()
    {
        string report = PlayJournal.Report(Notes);
        Assert.Contains("20 min 00 de jeu, niveau 2, 1 séance, 2 combats", report);
        Assert.Contains("(+15 min 10)  Première chasse", report);
        Assert.Contains("1 victoire, 1 défaite, 0 fuite", report);
        Assert.Contains("défaite : Maraudeur ×2 (niv. 3)", report);
        Assert.Contains("3 × Taille  (1,5 par combat", report);
        Assert.Contains("jamais jouées : Garde (2 combats)", report);
        Assert.Contains("14 min 00, à partir de 2 min 40", report);
        Assert.Contains("Bottes du messager", report);
    }

    [Fact]
    public void Report_OfAnEmptyJournal_IsStillAReport() => Assert.Contains("0 combat", PlayJournal.Report(new List<JournalNote>()));

    [Theory]
    [InlineData(8, "8 s")]
    [InlineData(245, "4 min 05")]
    [InlineData(4320, "1 h 12")]
    public void Clock_ReadsLikeAClock(double seconds, string text) => Assert.Equal(text, PlayJournal.Clock(seconds));
}
