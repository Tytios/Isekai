using System.Linq;
using Isekai.Simulation.World;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>Monstres vétérans : niveaux, titre, évolution, mort.</summary>
public class VeteranTests
{
    [Fact]
    public void KillingTheHero_GivesLevelsAndATitle()
    {
        var veterans = new Veterans();
        (VeteranRecord record, bool evolved) = veterans.RecordVictory("2,3", "Héros", victimIsHero: true, evolution: null);

        Assert.Equal(Veterans.LevelsPerHeroKill, record.Levels);
        Assert.False(evolved);
        Assert.Equal("alpha, tueur de Héros", Veterans.Title(record));
        Assert.Equal("alpha, tueur des Lames grises", Veterans.Title(record with { LastVictim = "Les Lames grises" }));
        Assert.Equal("alpha, tueur d'Isolde", Veterans.Title(record with { LastVictim = "Isolde" }));
        Assert.Equal(Veterans.LevelsPerHeroKill, veterans.LevelsOf("2,3"));
        Assert.Equal(0, veterans.LevelsOf("9,9"));
    }

    [Fact]
    public void EnoughVictories_MakeTheMonsterEvolve_Once()
    {
        var veterans = new Veterans();
        veterans.RecordVictory("lair", "Brann", false, "alpha_wolf");
        veterans.RecordVictory("lair", "Kael", false, "alpha_wolf");
        (VeteranRecord record, bool evolved) = veterans.RecordVictory("lair", "Lise", false, "alpha_wolf");

        Assert.True(evolved);
        Assert.Equal("alpha_wolf", record.EvolvedInto);
        Assert.Equal(0, record.Levels);
        Assert.Equal("le Redouté", Veterans.Title(record));

        (record, evolved) = veterans.RecordVictory("lair", "Héros", true, "alpha_wolf");
        Assert.False(evolved);
        Assert.Equal(2, record.Levels);
        Assert.Equal("le Fléau", Veterans.Title(record));
    }

    [Fact]
    public void Levels_AreCapped_AndLostWhenSlain()
    {
        var veterans = new Veterans();
        for (int i = 0; i < 10; i++)
        {
            veterans.RecordVictory("lair", "Héros", true, null);
        }

        Assert.Equal(Veterans.MaxLevels, veterans.LevelsOf("lair"));
        Assert.NotNull(veterans.Slain("lair"));
        Assert.Equal(0, veterans.LevelsOf("lair"));
        Assert.Null(veterans.Slain("lair"));
        Assert.Equal(15, Veterans.ScaledHp(10, 3));
        Assert.Equal(10, Veterans.ScaledHp(10, 0));
    }
}

/// <summary>Les vétérans survivent à la sauvegarde.</summary>
public class VeteranSaveTests
{
    [Fact]
    public void Veterans_RoundTripThroughTheSave()
    {
        var veterans = new Veterans();
        veterans.RecordVictory("4,-2", "héros", true, "alpha_wolf");
        var save = new Isekai.Simulation.Saves.SaveGame { World = new Isekai.Simulation.Saves.WorldSave { Veterans = veterans.Records.ToDictionary(kv => kv.Key, kv => kv.Value) } };

        var loaded = Isekai.Simulation.Saves.SaveCodec.FromJson(Isekai.Simulation.Saves.SaveCodec.ToJson(save));

        Assert.Equal(veterans.Of("4,-2"), new Veterans(loaded!.World.Veterans).Of("4,-2"));
    }
}
