using System.Linq;
using Isekai.Simulation.Common;
using Isekai.Simulation.Living;
using Isekai.Simulation.Town;
using Xunit;

namespace Isekai.Simulation.Tests;

public class CompaniesTests
{
    private static CompanyState Company(string name, AdventurerRank rank = AdventurerRank.F, int size = 3) => new(name, name, rank, 0, size, true);

    private static CrewBattle.Fighter[] Foes(int count, int level, int gear = 0) => Enumerable.Repeat(new CrewBattle.Fighter(level, gear), count).ToArray();

    [Fact]
    public void ANewWorld_HasBeginnersAndAFewKnownNames_ALoadedOneKeepsItsOwn()
    {
        var companies = new Companies();
        companies.Found(new SeededRandom(1));
        Assert.Equal(Companies.Wanted, companies.All.Count);
        Assert.Contains(companies.All, c => c.Rank == AdventurerRank.F);
        Assert.Contains(companies.All, c => c.Rank >= AdventurerRank.C);
        Assert.Equal(companies.All.Count, companies.All.Select(c => c.Name).Distinct().Count());

        var loaded = new Companies(new[] { Company("Gué") });
        loaded.Found(new SeededRandom(1));
        Assert.Single(loaded.All);
    }

    [Fact]
    public void Winning_ClimbsTheRanks()
    {
        var companies = new Companies(new[] { Company("Gué", size: 4) });
        var random = new SeededRandom(3);
        for (int i = 0; i < 30; i++)
        {
            companies.Engage(companies.All[0], Foes(1, 1), random);
        }

        Assert.True(companies.All[0].Rank > AdventurerRank.F);
    }

    [Fact]
    public void AHopelessFight_IsRefused_ARiskyOneSometimesKills()
    {
        var companies = new Companies(new[] { Company("Gué") });
        var random = new SeededRandom(4);
        Assert.True(companies.Engage(companies.All[0], Foes(3, 30, 60), random).Declined);
        Assert.True(companies.All[0].Alive);

        int deaths = Enumerable.Range(0, 300).Count(_ =>
        {
            var fresh = new Companies(new[] { Company("Gué", size: 2) });
            bool died = fresh.Engage(fresh.All[0], Foes(2, 2, 1), random).Died;
            Assert.Equal(!died, fresh.All[0].Alive);
            return died;
        });
        Assert.InRange(deaths, 1, 299);
    }

    [Fact]
    public void AJob_GoesToItsRank_NeverToTheDeadNorToThoseOnTheMap()
    {
        var companies = new Companies(new[]
        {
            Company("Morte", AdventurerRank.D) with { Alive = false }, Company("Débutants"), Company("Visibles", AdventurerRank.D),
            Company("Justes", AdventurerRank.D), Company("Légendes", AdventurerRank.S),
        });
        for (int i = 0; i < 40; i++)
        {
            Assert.Equal("Justes", companies.Pick(AdventurerRank.D, name => name == "Visibles", new SeededRandom(i))!.Name);
        }

        // Personne d'autre pour les très grosses affaires ; et sans légendes, elles attendent.
        Assert.Equal("Légendes", companies.Pick(AdventurerRank.S, _ => false, new SeededRandom(1))!.Name);
        Assert.Null(companies.Pick(AdventurerRank.S, name => name == "Légendes", new SeededRandom(1)));
    }

    [Fact]
    public void Time_HealsCompanies_AndReplacesTheLost_ButKeepsTheHerosFriends()
    {
        var companies = new Companies(new[] { Company("Seul", size: 1), Company("Oubliés") with { Alive = false }, Company("Amis") with { Alive = false, Reputation = 12 } });
        for (int step = 0; step < 600; step++)
        {
            companies.Rest(new SeededRandom(step + 1));
        }

        Assert.Equal(3, companies.All.First(c => c.Name == "Seul").Size);
        Assert.Equal(Companies.Wanted, companies.All.Count(c => c.Alive));
        Assert.DoesNotContain(companies.All, c => c.Name == "Oubliés");
        Assert.Contains(companies.All, c => c.Name == "Amis");
        Assert.Equal(companies.All.Count, companies.All.Select(c => c.Id).Distinct().Count());
    }

    [Fact]
    public void VisibleParties_AreAdoptedOnce_LearnFromRealFights_AndFall()
    {
        var companies = new Companies();
        companies.Adopt("Brann et ses gens", 3);
        companies.Adopt("Brann et ses gens", 5);
        Assert.Equal(3, Assert.Single(companies.All).Size);

        AdventurerRank? rank = null;
        for (int i = 0; i < 10 && rank is null; i++)
        {
            rank = companies.Triumph("Brann et ses gens", foes: 2);
        }

        Assert.Equal(AdventurerRank.E, rank);
        companies.Perish("Brann et ses gens");
        Assert.False(companies.All[0].Alive);
        Assert.Null(companies.Triumph("Inconnus", 2));
    }

    [Fact]
    public void FightingTogether_BuildsABond()
    {
        var companies = new Companies(new[] { Company("Gué") });
        companies.Befriend("Gué", cameToHelp: false);
        Assert.Equal(Affiliation.Neutral, companies.All[0].Bond);
        companies.Befriend("Gué", cameToHelp: true);
        Assert.Equal(Affiliation.Known, companies.All[0].Bond);
        for (int i = 0; i < 3; i++)
        {
            companies.Befriend("Gué", cameToHelp: true);
        }

        Assert.Equal(Affiliation.Allied, companies.All[0].Bond);
    }
}
