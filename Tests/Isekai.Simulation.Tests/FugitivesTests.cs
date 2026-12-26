using System.Linq;
using Isekai.Simulation.Hex;
using Isekai.Simulation.World;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>Les ennemis qui reviennent.</summary>
public class FugitivesTests
{
    private static readonly string[] Names = { "Grigou", "Mourle", "Tordoir" };
    private static readonly string[] Marks = { "le Boiteux|avec une jambe qui traîne", "la Balafre|avec une balafre toute fraîche" };

    private static Fugitive Add(Fugitives book, int day = 3, bool won = false, string? weapon = null) => book.Remember("marauder", Names, Marks, day, new HexCoord(4, -2), won, weapon)!;

    [Fact]
    public void HeGetsANameAndAMark_AndComesBackLater()
    {
        var book = new Fugitives();
        Fugitive man = Add(book);

        Assert.Equal("Grigou le Boiteux", man.Name);
        Assert.Equal("avec une jambe qui traîne", man.Mark);
        Assert.Empty(book.Back(3));
        Assert.Same(man, Assert.Single(book.Back(3 + Fugitives.DaysAway)));
    }

    [Fact]
    public void OnlyAFewAtOnce_WithDifferentNames()
    {
        var book = new Fugitives();
        Assert.NotEqual(Add(book).Name, Add(book).Name);
        Assert.Null(book.Remember("marauder", Names, Marks, 3, HexCoord.Zero, won: false));

        Assert.True(book.Forget(book.All[0].Id));
        Assert.NotNull(book.Remember("marauder", Names, Marks, 3, HexCoord.Zero, won: false));
        Assert.Equal(2, book.All.Select(f => f.Id).Distinct().Count());
        Assert.False(book.Forget("personne"));
    }

    [Fact]
    public void WhoWinsGrowsFaster_KeepsTheFirstWeapon_AndStaysBeatable()
    {
        var book = new Fugitives();
        string id = Add(book, won: true, weapon: "dagger").Id;
        Assert.Equal(2, book.Find(id)!.Levels);

        for (int day = 5; day < 12; day++)
        {
            book.Again(id, day, won: true, "bow");
        }

        Assert.Equal(Fugitives.MaxLevels, book.Find(id)!.Levels);
        Assert.Equal("dagger", book.Find(id)!.WeaponId);
        Assert.Empty(book.Back(12));
        Assert.Null(book.Again("personne", 1, won: false));
    }

    [Fact]
    public void ASavedBook_KeepsCounting()
    {
        var book = new Fugitives();
        Fugitive first = Add(book);
        var restored = new Fugitives(book.All, book.Count);
        Assert.Equal(first, restored.Find(first.Id));
        Assert.NotEqual(first.Id, Add(restored).Id);
    }
}
