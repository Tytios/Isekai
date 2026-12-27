using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Progression;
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

    /// <summary>Qui tape juste ramène tout ; la barre est plus longue pour une bête coriace, et un geste parfait l'abrège.</summary>
    [Theory]
    [InlineData(0.35, 4)]
    [InlineData(0.7, 6)]
    [InlineData(1.0, 8)]
    [InlineData(1.25, 12)]
    public void QuiTapeJusteRameneTout(double strength, int length)
    {
        var fish = new Catch(Roach with { Strength = strength, Length = length }, 20);
        for (int cast = 0; cast < 40; cast++)
        {
            FishingLine good = Play(fish, cast, l => l.Stroke.Window * 0.6, out double seconds);
            Assert.Equal((FishingStage.Landed, 0, good.Length), (good.Stage, good.Misses, good.Stroke.Number));
            Assert.InRange(seconds, 5, 40);
            Assert.True(Play(fish, cast, _ => 0, out _).Stroke.Number < good.Stroke.Number);
        }
    }

    [Fact]
    public void TroisRatesCassentLeFil()
    {
        FishingLine line = Play(new Catch(Roach, 20), 3, _ => null, out _);
        Assert.Equal((FishingStage.Lost, FishingEnd.Snapped, FishingLine.MaxMisses), (line.Stage, line.End, line.Misses));
        Assert.Equal(FishingEnd.Snapped, Play(new Catch(Roach, 20), 3, l => -l.Stroke.Window * 1.5, out _).End);
    }

    /// <summary>Une bonne canne élargit la bande, une canne usée la rétrécit, et l'option d'accessibilité la double.</summary>
    [Fact]
    public void LaCanneFaitLaBande()
    {
        double Window(double strength, double reach, bool wide = false) => new FishingLine(new Catch(Roach with { Strength = strength }, 20), 1, 1, reach, wide).Stroke.Window;
        var rod = new FishingRod("rod", 1.4);
        Assert.True(Window(0.35, rod.Reach) > Window(0.35, 1));
        Assert.True(Window(1.25, 1) < Window(0.35, 1) * 0.45, "les gros doivent demander une main sûre");
        Assert.True(Window(0.35, 1) > 0.17, "le premier poisson doit rester facile");
        Assert.Equal(Window(1, 1) * 2, Window(1, 1, wide: true), 6);
        Assert.True(rod.ReachWhen(Condition.Spent) < rod.ReachWhen(Condition.Worn) && rod.ReachWhen(Condition.Worn) < rod.ReachWhen(Condition.Good));
    }

    /// <summary>Les eaux lointaines ont leurs espèces, et une rareté tient toujours au même coin.</summary>
    [Fact]
    public void ChaqueCoinASesPoissons()
    {
        FishKind gold = Roach with { Id = "gold", IsRare = true, Far = 20 }, deep = Roach with { Id = "deep", Near = 30 };
        FishKind[] kinds = { Roach, gold, deep };
        List<HexCoord> close = HexCoord.Range(HexCoord.Zero, 12).ToList();
        int rare = close.Count(c => Fishing.RareOf(c, kinds, 4) == gold);
        Assert.InRange(rare, close.Count / 5, close.Count / 2);
        Assert.All(close, c => Assert.Equal(Fishing.RareOf(c, kinds, 4), Fishing.RareOf(c, kinds, 4)));
        Assert.All(close, c => Assert.DoesNotContain(deep, Fishing.KindsAt(c, kinds, 4)));
        Assert.All(close, c => Assert.Equal(Fishing.RareOf(c, kinds, 4) is not null, Fishing.KindsAt(c, kinds, 4).Contains(gold)));
        Assert.Equal(new[] { Roach, deep }, Fishing.KindsAt(new HexCoord(35, 0), kinds, 4));
    }

    [Fact]
    public void TropTotOuTropTardIlSEnVa()
    {
        var soon = new FishingLine(new Catch(Roach, 20), 1, 1);
        soon.Tick(0.1, true);
        Assert.Equal(FishingEnd.TooSoon, soon.End);
        var late = new FishingLine(new Catch(Roach, 20), 1, 1);
        for (int i = 0; i < 200 && !late.IsOver; i++)
        {
            late.Tick(0.1, false);
        }

        Assert.Equal(FishingEnd.TooLate, late.End);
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

    /// <param name="offset">Écart de l'appui avec le bon moment ; rien : on n'appuie pas.</param>
    private static FishingLine Play(Catch fish, int cast, Func<FishingLine, double?> offset, out double seconds)
    {
        var line = new FishingLine(fish, 7, cast);
        seconds = 0;
        while (!line.IsOver && seconds < 300)
        {
            bool press = line.Stage == FishingStage.Bite || (line.Stage == FishingStage.Fight && offset(line) is { } at && line.Elapsed >= line.Stroke.Lead + at - 0.0005);
            line.Tick(1 / 1000.0, press);
            seconds += 1 / 1000.0;
        }

        return line;
    }
}
