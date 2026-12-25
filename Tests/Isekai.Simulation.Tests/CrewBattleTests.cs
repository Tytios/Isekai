using System;
using Isekai.Simulation.Common;
using Isekai.Simulation.Living;
using Isekai.Simulation.Town;
using Xunit;

namespace Isekai.Simulation.Tests;

public class CrewBattleTests
{
    private sealed class Seq(int seed) : IRandom
    {
        private readonly Random _r = new(seed);

        public int Next(int minInclusive, int maxExclusive) => _r.Next(minInclusive, maxExclusive);
    }

    [Fact]
    public void Strongest_crew_wins_most_fights_and_weakest_loses()
    {
        var strong = new[] { new CrewBattle.Fighter(12, 20), new CrewBattle.Fighter(12, 20) };
        var weak = new[] { new CrewBattle.Fighter(1, 0) };
        var foes = new[] { new CrewBattle.Fighter(6, 4), new CrewBattle.Fighter(6, 4) };

        Assert.True(CrewBattle.Odds(strong, foes, new Seq(1)) > 90);
        Assert.True(CrewBattle.Odds(weak, foes, new Seq(1)) < 5);
    }

    [Fact]
    public void Fights_are_deterministic_for_the_same_seed()
    {
        var crew = CrewBattle.CrewOf(AdventurerRank.D, 3, new Seq(7));
        var foes = CrewBattle.FoesOf(AdventurerRank.D, 3, 0, new Seq(8));

        Assert.Equal(CrewBattle.Fight(crew, foes, new Seq(9)), CrewBattle.Fight(crew, foes, new Seq(9)));
    }

    [Fact]
    public void Higher_ranks_face_stronger_foes()
    {
        int low = CrewBattle.Odds(CrewBattle.CrewOf(AdventurerRank.F, 3, new Seq(3)), CrewBattle.FoesOf(AdventurerRank.F, 3, 0, new Seq(4)), new Seq(5));
        int high = CrewBattle.Odds(CrewBattle.CrewOf(AdventurerRank.F, 3, new Seq(3)), CrewBattle.FoesOf(AdventurerRank.S, 3, 0, new Seq(4)), new Seq(5));

        Assert.True(low > high);
    }

    [Fact]
    public void Crews_refuse_suicidal_jobs_but_sometimes_try_risky_ones()
    {
        Assert.False(CrewBattle.Accepts(5, new Seq(1)));
        Assert.True(CrewBattle.Accepts(60, new Seq(1)));

        int taken = 0;
        var random = new Seq(2);
        for (int i = 0; i < 1000; i++)
        {
            taken += CrewBattle.Accepts(28, random) ? 1 : 0;
        }

        Assert.InRange(taken, 150, 350);
    }

    [Fact]
    public void Reward_grows_as_odds_fall()
    {
        Assert.Equal(1.0, CrewBattle.Reward(50), 3);
        Assert.Equal(1.5, CrewBattle.Reward(0), 3);
        Assert.True(CrewBattle.Reward(20) > CrewBattle.Reward(40));
    }
}
