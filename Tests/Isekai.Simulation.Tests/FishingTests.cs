using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Hex;
using Isekai.Simulation.World;
using Xunit;

namespace Isekai.Simulation.Tests;

public class FishingTests
{
    private static readonly FishKind Roach = new("roach", 10, Array.Empty<Season>(), 6, 20, 0.35, 12, 28);
    private static readonly FishKind Eel = new("eel", 6, new[] { Season.Spring, Season.Summer }, 20, 5, 0.7, 35, 90);
    private static readonly FishKind Old = new("old", 1, Array.Empty<Season>(), 21, 4, 1.25, 140, 200, LikesRain: true);
    private static readonly FishKind[] All = { Roach, Eel, Old };

    [Fact]
    public void ChacunMordASonHeure()
    {
        Assert.True(Roach.Bites(Season.Winter, 12, false));
        Assert.False(Roach.Bites(Season.Winter, 21, false));
        Assert.True(Eel.Bites(Season.Summer, 23, false));
        Assert.True(Eel.Bites(Season.Summer, 3, false));
        Assert.False(Eel.Bites(Season.Winter, 23, false));
        Assert.False(Old.Bites(Season.Summer, 23, false));
        Assert.True(Old.Bites(Season.Summer, 23, true));
        Assert.Null(Fishing.Pick(All, Season.Winter, 23, false, 1, 1));
        Assert.All(Enumerable.Range(0, 60), c => Assert.Equal("roach", Fishing.Pick(All, Season.Summer, 12, true, 1, c)!.Kind.Id));
        Assert.Contains(Enumerable.Range(0, 60), c => Fishing.Pick(All, Season.Summer, 23, true, 1, c)!.Kind.Id == "old");
    }

    [Fact]
    public void LeMemeLancerDonneLeMemePoisson()
    {
        List<Catch> sizes = Enumerable.Range(0, 400).Select(c => Fishing.Pick(All, Season.Summer, 12, false, 5, c)!).ToList();
        Assert.Equal(sizes, Enumerable.Range(0, 400).Select(c => Fishing.Pick(All, Season.Summer, 12, false, 5, c)!));
        Assert.All(sizes, s => Assert.InRange(s.Size, 12, 28));
        Assert.True(sizes.Count(s => s.Size < 20) > sizes.Count(s => s.Size > 20) * 2, "les belles prises doivent rester rares");
    }

    [Fact]
    public void OnPecheDepuisUneRiveOuLOnTientDebout()
    {
        HexCell World(HexCoord c) => new() { Terrain = c.Q > 0 ? HexTerrain.Water : HexTerrain.Grass };
        var spots = HexCoord.Range(HexCoord.Zero, 12).Select(c => (Cell: c, Bank: Fishing.BankOf(c, World, 3))).Where(s => s.Bank is not null).ToList();
        Assert.NotEmpty(spots);
        Assert.All(spots, s => Assert.True(s.Cell.Q == 1 && s.Bank!.Value.Q <= 0 && s.Bank.Value.DistanceTo(s.Cell) == 1));
        Assert.Equal(spots, HexCoord.Range(HexCoord.Zero, 12).Select(c => (c, Fishing.BankOf(c, World, 3))).Where(s => s.Item2 is not null).ToList());
    }

    /// <summary>Qui lâche quand ça tire ramène tout, même le plus fort ; qui s'entête casse son fil sur les gros.</summary>
    [Theory]
    [InlineData(0.35)]
    [InlineData(0.7)]
    [InlineData(1.0)]
    [InlineData(1.25)]
    public void LaPatienceSuffit(double strength)
    {
        var fish = new Catch(Roach with { Strength = strength }, 20);
        for (int cast = 0; cast < 80; cast++)
        {
            FishingLine calm = Play(fish, cast, l => !l.Pulling && l.Tension < 0.8, out double seconds);
            Assert.Equal(FishingStage.Landed, calm.Stage);
            Assert.InRange(seconds, 5, 45);
        }

        int snapped = Enumerable.Range(0, 80).Count(c => Play(fish, c, _ => true, out _).End == FishingEnd.Snapped);
        Assert.True(strength >= 0.7 ? snapped == 80 : snapped < 80, $"{snapped} fils cassés sur 80");
    }

    [Fact]
    public void TropTotOuTropTardIlSEnVa()
    {
        var soon = new FishingLine(new Catch(Roach, 20), 1, 1);
        soon.Tick(0.1, true, true);
        Assert.Equal(FishingEnd.TooSoon, soon.End);
        var late = new FishingLine(new Catch(Roach, 20), 1, 1);
        for (int i = 0; i < 200 && !late.IsOver; i++)
        {
            late.Tick(0.1, false, false);
        }

        Assert.Equal(FishingEnd.TooLate, late.End);
        FishingLine dropped = Play(new Catch(Old, 150), 2, _ => false, out _);
        Assert.Equal(FishingEnd.GotAway, dropped.End);
    }

    [Fact]
    public void LeCarnetRetientLaPlusBelle()
    {
        (FishingSave log, bool record) = Fishing.Note(new FishingSave(), new Catch(Roach, 18));
        Assert.False(record, "la première n'est le record de rien");
        (log, record) = Fishing.Note(log, new Catch(Roach, 15));
        Assert.False(record);
        (log, record) = Fishing.Note(log, new Catch(Roach, 25));
        Assert.True(record);
        Assert.Equal(25, log.Best["roach"]);
    }

    private static FishingLine Play(Catch fish, int cast, Func<FishingLine, bool> hold, out double seconds)
    {
        var line = new FishingLine(fish, 7, cast);
        seconds = 0;
        while (!line.IsOver && seconds < 300)
        {
            line.Tick(1 / 60.0, line.Stage == FishingStage.Bite, line.Stage == FishingStage.Fight && hold(line));
            seconds += 1 / 60.0;
        }

        return line;
    }
}
