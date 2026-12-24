using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Living;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Saves;
using Isekai.Simulation.Town;
using Isekai.Simulation.World;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>Le joueur s'absente : le monde vit, le héros ne perd rien.</summary>
public class WorldCatchUpTests
{
    private static readonly DateTime Saved = new(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(1, 0)]
    [InlineData(7.9, 0)]
    [InlineData(8, 1)]
    [InlineData(20, 2)]
    [InlineData(24, 3)]
    [InlineData(24 * 30, 3)]
    public void Absence_CountsWholeDays_WithACap(double hours, int days)
        => Assert.Equal(days, WorldCatchUp.Days(Saved, Saved.AddHours(hours)));

    [Fact]
    public void ASaveWithoutADate_HasNoAbsence() => Assert.Equal(0, WorldCatchUp.Days(default, Saved));

    [Fact]
    public void WhatBelongsToTheHero_WaitsForThem()
    {
        const double now = 5000;
        var promised = new Journey { Peddler = "maude", Trip = 4, DepartsAt = now + 100, WantsEscort = true };
        var other = new Journey { Peddler = "anselme", Trip = 2, DepartsAt = now + 100 };
        var save = new SaveGame
        {
            Hero = new HeroSave { Meal = MealSave.Eat("stew", now), Hands = new HandMarksSave(1, 0.5, now, now + 60) },
            Guild = new GuildSave { Active = { new QuestProgressSave(promised.EscortId, 0) } },
            World = new WorldSave { PlaySeconds = now, Carcasses = { new Carcass("bear", 1, 2, 3, now - 10) }, Living = new LivingSave { Step = 16, Journeys = { promised, other } } },
        };

        SaveGame back = WorldCatchUp.Skip(save, 3);

        double shift = back.World.PlaySeconds - now;
        Assert.Equal(3, DayClock.Day(back.World.PlaySeconds) - DayClock.Day(now));
        Assert.Equal(DayClock.Hour(now), DayClock.Hour(back.World.PlaySeconds), 6);
        Assert.Equal(save.Hero.Meal!.Until - now, back.Hero.Meal!.Until - back.World.PlaySeconds, 6);
        Assert.Equal(60, back.Hero.Hands!.BandageUntil - back.World.PlaySeconds, 6);
        Assert.Equal(10, back.World.PlaySeconds - back.World.Carcasses.Single().At, 6);
        Assert.Equal(promised.DepartsAt + shift, back.World.Living!.Journeys[0].DepartsAt);
        // Les autres n'attendent pas : c'est au monde de les faire partir.
        Assert.Equal(other.DepartsAt, back.World.Living.Journeys[1].DepartsAt);
        Assert.Equal(16, back.World.Living.Step);
        Assert.Same(save, WorldCatchUp.Skip(save, 0));
    }
}
