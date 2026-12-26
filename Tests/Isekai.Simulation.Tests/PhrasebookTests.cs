using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Isekai.Simulation.Texts;
using Xunit;

namespace Isekai.Simulation.Tests;

public class PhrasebookTests
{
    private static Phrasebook Book() => new(new Dictionary<string, string>
    {
        ["Loup maigre"] = "Lean wolf",
        ["Morsure"] = "Bite",
        ["la forge"] = "the forge",
        ["{lieu}, on a vu un ours."] = "{lieu}, someone saw a bear.",
        ["Un pas. Puis un autre."] = "One step. Then another.",
        ["{dmg} dégâts au contact."] = "Deal {dmg} damage to an adjacent target.",
        ["RETOUR"] = "BACK",
        ["Bonne route."] = "Safe travels.",
        ["Tu reçois {0}."] = "You receive {0}.",
        ["{0} attaque {1} avec {2}"] = "{0} uses {2} on {1}",
        ["ATTAQUER {0}"] = "ATTACK {0}",
        ["{0} jour{1}"] = "{0} day{1}",
        ["Bonjour, {nom} !"] = "Hello, {nom}!",
        ["PV {0}"] = "HP {0}",
        ["niv. {0}"] = "lv. {0}",
    });

    [Fact]
    public void The_english_table_keeps_every_hole()
    {
        string folder = Directory.GetCurrentDirectory();
        while (!File.Exists(Path.Combine(folder, "project.godot")))
        {
            folder = Path.GetDirectoryName(folder)!;
        }

        string table = File.ReadAllText(Path.Combine(folder, "Locale", "en.po"));
        List<Match> entries = Regex.Matches(table, "^msgid \"(.+)\"\r?\nmsgstr \"(.*)\"", RegexOptions.Multiline).ToList();
        Assert.True(entries.Count > 4000);
        Assert.All(entries, entry =>
        {
            Assert.NotEqual(string.Empty, entry.Groups[2].Value);
            Assert.Equal(Holes(entry.Groups[1].Value), Holes(entry.Groups[2].Value));
        });

        static string Holes(string text) => string.Join(' ', Regex.Matches(text, @"\{\w+\}").Select(h => h.Value).Distinct().Order());
    }

    [Theory]
    [InlineData("Loup maigre", "Lean wolf")]
    [InlineData("LOUP MAIGRE", "LEAN WOLF")]
    [InlineData("La forge", "The forge")]
    [InlineData("La forge, on a vu un ours.", "The forge, someone saw a bear.")]
    [InlineData("Un pas. 3 jours", "One step. 3 days")]
    [InlineData("Un pas.\nBonne route.", "One step.\nSafe travels.")]
    [InlineData("Morsure ×2, Loup maigre ×1", "Bite ×2, Lean wolf ×1")]
    [InlineData("E : ATTAQUER HILDA", "E: ATTACK HILDA")]
    [InlineData("Morsure (la forge)", "Bite (the forge)")]
    [InlineData("LOUP MAIGRE  12 / 20", "LEAN WOLF  12 / 20")]
    [InlineData("« Un pas. Bonne route. »", "“One step. Safe travels.”")]
    [InlineData("niv. 1  ·  4 PD\nUn pas.\n4 dégâts au contact.", "lv. 1  ·  4 PD\nOne step.\nDeal 4 damage to an adjacent target.")]
    [InlineData("« Un pas. Bonne route. »\nBonne route.", "“One step. Safe travels.”\nSafe travels.")]
    [InlineData("« Bonne route.", "“Safe travels.")]
    [InlineData("◆ Bonne route.", "◆ Safe travels.")]
    [InlineData("— Loup maigre", "— Lean wolf")]
    [InlineData("Tu reçois Loup maigre.", "You receive Lean wolf.")]
    [InlineData("Loup maigre attaque Hilda avec Morsure", "Lean wolf uses Bite on Hilda")]
    [InlineData("ATTAQUER LOUP MAIGRE", "ATTACK LEAN WOLF")]
    [InlineData("3 jours", "3 days")]
    [InlineData("1 jour", "1 day")]
    [InlineData("Bonjour, Léane !", "Hello, Léane!")]
    [InlineData("Loup maigre  ·  niv. 3\nPV 12/20", "Lean wolf  ·  lv. 3\nHP 12/20")]
    [InlineData("  RETOUR ", "  BACK ")]
    [InlineData("Bonne route. Bonne route.", "Safe travels. Safe travels.")]
    [InlineData("12 / 20", "12 / 20")]
    [InlineData("", "")]
    public void TranslatesWhatIsShown(string french, string english) => Assert.Equal(english, Book().Translate(french));

    [Fact]
    public void UnknownTextIsKeptAndNoted()
    {
        Phrasebook book = Book();
        Assert.Equal("Une phrase oubliée.", book.Translate("Une phrase oubliée."));
        Assert.Contains("Une phrase oubliée.", book.Missing);
    }

    [Fact]
    public void PlayerNamesInsideASentenceAreLeftAlone()
        => Assert.Equal("You receive {Zorg}.", Book().Translate("Tu reçois {Zorg}."));
}
