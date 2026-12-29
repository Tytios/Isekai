using System.Linq;
using Isekai.Simulation.Feel;
using Xunit;

namespace Isekai.Simulation.Tests;

public class ActionHabitsTests
{
    [Theory]
    [InlineData("cueillir de l’ayapana", "Cueillir")]
    [InlineData("t’asseoir à la grande table", "S'asseoir")]
    [InlineData("te coucher", "Dormir")]
    [InlineData("s’adresser au percepteur", "Parler")]
    [InlineData("aller voir la digue", "Voir")]
    [InlineData("sortir", "Sortir")]
    [InlineData("", "")]
    public void A_prompt_becomes_one_word(string prompt, string word) => Assert.Equal(word, ActionHabits.WordOf(prompt));

    [Fact]
    public void Only_someone_s_door_keeps_a_name()
    {
        Assert.Equal("Odric", ActionHabits.PlaceOf("entrer chez Odric"));
        Assert.Equal("", ActionHabits.PlaceOf("rentrer chez toi"));
        Assert.Equal("", ActionHabits.PlaceOf("sortir"));
    }

    [Fact]
    public void The_word_goes_away_with_habit_and_survives_a_save()
    {
        var habits = new ActionHabits();
        foreach (int _ in Enumerable.Range(0, ActionHabits.Enough - 1))
        {
            habits.Did("Cueillir");
        }

        Assert.False(habits.Knows("Cueillir"));
        var again = new ActionHabits();
        again.Restore(habits.Capture());
        again.Did("Cueillir");
        Assert.True(again.Knows("Cueillir"));
        Assert.False(again.Knows("Parler"));
    }
}
