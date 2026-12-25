using System;
using System.Linq;
using Isekai.Simulation.Common;
using Isekai.Simulation.Living;
using Isekai.Simulation.Town;
using Xunit;

namespace Isekai.Simulation.Tests;

public class CompaniesTests
{
    private sealed class Seq(int seed) : IRandom
    {
        private readonly Random _r = new(seed);

        public int Next(int minInclusive, int maxExclusive) => _r.Next(minInclusive, maxExclusive);
    }

    [Fact]
    public void Recruit_keeps_the_wanted_number_of_living_companies()
    {
        var companies = new Companies();
        companies.Recruit(new Seq(1));

        Assert.Equal(Companies.Wanted, companies.All.Count(c => c.Alive));
        Assert.All(companies.All, c => Assert.Equal(AdventurerRank.F, c.Rank));
        Assert.Equal(companies.All.Count, companies.All.Select(c => c.Name).Distinct().Count());
    }

    [Fact]
    public void Companies_that_keep_winning_climb_the_ranks()
    {
        var companies = new Companies();
        companies.Recruit(new Seq(2), 1);
        CompanyState company = companies.All[0];
        var easy = new[] { new CrewBattle.Fighter(1, 0) };
        var random = new Seq(3);

        bool promoted = false;
        for (int i = 0; i < 400 && !promoted; i++)
        {
            Engagement e = companies.Engage(companies.All[0], easy, random);
            promoted = e.PromotedTo is not null;
        }

        Assert.True(promoted);
        Assert.True(companies.All[0].Rank > AdventurerRank.F);
    }

    [Fact]
    public void Hopeless_companies_die_when_they_are_defeated_outright()
    {
        var companies = new Companies(new[] { new CompanyState("x", "Test", AdventurerRank.F, 0, 1, true) });
        var brutes = new[] { new CrewBattle.Fighter(30, 60), new CrewBattle.Fighter(30, 60), new CrewBattle.Fighter(30, 60) };
        var random = new Seq(4);

        // Devant une annonce désespérée, elle refuse : elle ne meurt pas pour rien.
        Assert.True(companies.Engage(companies.All[0], brutes, random).Declined);
        Assert.True(companies.All[0].Alive);

        // Devant une annonce risquée, elle part parfois et peut tomber : sur beaucoup de compagnies neuves, quelques-unes tombent.
        var risky = new[] { new CrewBattle.Fighter(1, 1), new CrewBattle.Fighter(1, 1) };
        int deaths = 0;
        for (int i = 0; i < 300; i++)
        {
            var fresh = new Companies(new[] { new CompanyState("x", "Test", AdventurerRank.F, 0, 1, true) });
            deaths += fresh.Engage(fresh.All[0], risky, random).Died ? 1 : 0;
            if (!fresh.All[0].Alive)
            {
                Assert.Null(fresh.Pick(random));
            }
        }

        Assert.InRange(deaths, 1, 299);
    }

    [Fact]
    public void Helping_a_company_builds_a_bond_step_by_step()
    {
        var companies = new Companies(new[] { new CompanyState("a", "Gués", AdventurerRank.E, 0, 2, true) });
        Assert.Equal(Affiliation.Neutral, companies.All[0].Bond);

        companies.Befriend("a", inDanger: false);
        Assert.Equal(Affiliation.Neutral, companies.All[0].Bond);
        companies.Befriend("a", inDanger: true);
        Assert.Equal(Affiliation.Known, companies.All[0].Bond);
        for (int i = 0; i < 5; i++)
        {
            companies.Befriend("a", inDanger: true);
        }

        Assert.Equal(Affiliation.Allied, companies.All[0].Bond);
        companies.Befriend("inconnue", inDanger: true);
        Assert.Single(companies.All);
    }

    [Fact]
    public void Visible_parties_are_adopted_once_and_fall_with_their_company()
    {
        var companies = new Companies();
        companies.Adopt("Brann et ses gens", 3);
        companies.Adopt("Brann et ses gens", 5);
        Assert.Single(companies.All);
        Assert.Equal(3, companies.All[0].Size);

        Assert.True(companies.Perish("Brann et ses gens"));
        Assert.False(companies.All[0].Alive);
        Assert.False(companies.Perish("Brann et ses gens"));
        Assert.False(companies.Perish("Inconnus"));
    }

    [Fact]
    public void Companies_wiped_out_in_a_fight_are_reported_once()
    {
        var companies = new Companies(new[] { new CompanyState("x", "Tombés", AdventurerRank.F, 0, 1, true) });
        var brutal = new[] { new CrewBattle.Fighter(1, 1), new CrewBattle.Fighter(1, 1) };
        var random = new Seq(11);

        for (int i = 0; i < 300 && companies.All[0].Alive; i++)
        {
            var fresh = new Companies(new[] { new CompanyState("y", "Tombés", AdventurerRank.F, 0, 1, true) });
            fresh.Engage(fresh.All[0], brutal, random);
            if (!fresh.All[0].Alive)
            {
                Assert.Equal(new[] { "Tombés" }, fresh.TakeFallen());
                Assert.Empty(fresh.TakeFallen());
                return;
            }
        }

        Assert.Fail("Aucune compagnie n'est tombée.");
    }

    [Fact]
    public void Dead_companies_are_never_picked()
    {
        var companies = new Companies(new[]
        {
            new CompanyState("a", "Morte", AdventurerRank.F, 0, 2, false),
            new CompanyState("b", "Vivante", AdventurerRank.E, 0, 2, true),
        });

        for (int i = 0; i < 20; i++)
        {
            Assert.Equal("b", companies.Pick(new Seq(i))!.Id);
        }
    }
}
