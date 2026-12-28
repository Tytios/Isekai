using System.Linq;
using Isekai.Simulation.Feel;
using Isekai.Simulation.World;
using Xunit;

namespace Isekai.Simulation.Tests;

public class SoundscapeTests
{
    private static Weather Sky(WeatherKind kind = WeatherKind.Clear, Season season = Season.Spring) => new(kind, kind == WeatherKind.Clear ? 0f : 1f, season);

    private static Surroundings Woods(double hour, Weather? sky = null) => new(hour, sky ?? Sky()) { Trees = 0.8f };

    [Fact]
    public void Birds_sing_at_dawn_and_crickets_at_night()
    {
        Ambience dawn = Soundscape.Of(Woods(7)), noon = Soundscape.Of(Woods(13)), night = Soundscape.Of(Woods(0));
        Assert.True(dawn.Birds > noon.Birds && noon.Birds > 0f);
        Assert.Equal(0f, night.Birds);
        Assert.Equal(0f, noon.Crickets);
        Assert.True(night.Crickets > 0.2f);
    }

    [Fact]
    public void Everything_that_lives_falls_silent_when_a_beast_is_near()
    {
        Ambience calm = Soundscape.Of(Woods(7)), hunted = Soundscape.Of(Woods(7) with { Danger = 1f });
        Assert.True(calm.Birds > 0.5f);
        Assert.Equal(0f, hunted.Birds);
        Assert.Equal(calm.Leaves, hunted.Leaves);
    }

    [Fact]
    public void Rain_hushes_the_birds_and_winter_the_crickets()
    {
        Assert.True(Soundscape.Of(Woods(7, Sky(WeatherKind.Storm))).Birds < 0.01f);
        Assert.True(Soundscape.Of(Woods(7, Sky(WeatherKind.Storm))).Leaves > Soundscape.Of(Woods(7)).Leaves);
        Assert.Equal(0f, Soundscape.Of(Woods(0, Sky(season: Season.Winter))).Crickets);
    }

    [Fact]
    public void Walls_muffle_the_outside_and_a_cave_shuts_it_out()
    {
        Surroundings bank = Woods(7) with { Water = 1f };
        Assert.True(Soundscape.Of(bank with { Indoors = true }).Water < 0.3f);
        Ambience cave = Soundscape.Of(bank with { Underground = true });
        Assert.Equal((0f, 0f, 1f), (cave.Birds, cave.Water, cave.Cave));
    }

    [Theory]
    [InlineData(Season.Spring)]
    [InlineData(Season.Summer)]
    [InlineData(Season.Autumn)]
    [InlineData(Season.Winter)]
    public void Nothing_ever_goes_out_of_bounds(Season season)
    {
        for (double hour = 0; hour < 24; hour += 0.25)
        {
            Ambience heard = Soundscape.Of(new Surroundings(hour, Sky(season: season)) { Trees = 1f, Water = 1f });
            Assert.All(new[] { heard.Birds, heard.Crickets, heard.Cicadas, heard.Leaves, heard.Water, heard.Cave }, v => Assert.InRange(v, 0f, 1f));
        }
    }

    [Fact]
    public void ALake_LapsNowAndThen_AndIsMostlySilent()
    {
        float[] minutes = Enumerable.Range(0, 600).Select(i => Soundscape.Lapping(i)).ToArray();
        Assert.All(minutes, v => Assert.InRange(v, 0f, 1f));
        Assert.Contains(minutes, v => v > 0.9f);
        Assert.True(minutes.Count(v => v == 0f) > 400, "l'eau doit se taire les deux tiers du temps");
    }
}
