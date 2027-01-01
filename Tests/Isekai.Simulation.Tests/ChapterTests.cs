using System;
using System.Linq;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Town;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>Chapitre 1 : ceux que la mort remplace, et les épreuves pour entrer dans un ordre.</summary>
public class ChapterTests
{
    private static readonly string[] Others = { "nella", "aubree", "tansy" };

    private static OrderTrial Trial(ClauseKind kind, int amount = 0) => new("shield", new ClauseDefinition("t", kind, amount, 0f), 8);

    [Fact]
    public void Hilda_goes_first_then_others_and_nobody_twice()
    {
        var gone = new Erasures();
        Assert.False(gone.HasBegun);
        Assert.Equal(Erasures.First, gone.Take(Others, 5));
        string?[] next = Enumerable.Range(0, 4).Select(_ => gone.Take(Others, 5)).ToArray();

        Assert.Equal(Others.OrderBy(o => o), next.Take(3).OrderBy(o => o));
        Assert.Null(next[3]);
        Assert.Equal(4, new Erasures(gone.Capture()).Capture().Count);
    }

    [Fact]
    public void The_same_world_erases_the_same_people()
    {
        string?[] Run(string[] people)
        {
            var gone = new Erasures(new[] { Erasures.First });
            return people.Select(_ => gone.Take(people, 31)).ToArray();
        }

        Assert.Equal(Run(Others), Run(Others.AsEnumerable().Reverse().ToArray()));
    }

    [Fact]
    public void A_trial_wants_the_right_weapon_real_foes_and_the_manner()
    {
        OrderTrial trial = Trial(ClauseKind.Steadfast);
        Assert.Equal(TrialVerdict.OtherWeapon, trial.Judge(new FightFacts(), new[] { "sword" }, new[] { 9 }));
        Assert.Equal(TrialVerdict.TooEasy, trial.Judge(new FightFacts(), new[] { "shield" }, new[] { 3, 4 }));
        Assert.Equal(TrialVerdict.Broken, trial.Judge(new FightFacts { Retreats = 1 }, new[] { "shield" }, new[] { 4, 4 }));
        Assert.Equal(TrialVerdict.Passed, trial.Judge(new FightFacts(), new[] { "sword", "shield" }, new[] { 4, 4 }));
    }

    [Theory]
    [InlineData(ClauseKind.Parry, 2)]
    [InlineData(ClauseKind.Guard, 2)]
    [InlineData(ClauseKind.Prepared, 0)]
    public void Feats_are_not_free(ClauseKind kind, int amount)
    {
        Assert.False(Trial(kind, amount).Rule.Holds(new FightFacts()));
        Assert.True(Trial(kind, amount).Rule.Holds(new FightFacts { Parries = 2, Blocks = 2, PreparedHits = 1 }));
    }

    [Fact]
    public void Stepping_away_is_a_retreat_stepping_closer_is_not()
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        var combat = new CombatSession(TestCards.OpenField(), new[] { hero, TestCards.Monster(new HexCoord(3, 0), hp: 90) }, new CombatRules(), new SeededRandom(1));
        var facts = new FightFacts();
        facts.Follow(combat, hero);
        combat.Start();
        while (combat.Current != hero)
        {
            combat.EndTurn(combat.Current!);
        }

        Assert.True(combat.TryMove(hero, new HexCoord(1, 0)));
        Assert.Equal(0, facts.Retreats);
        Assert.True(combat.TryMove(hero, HexCoord.Zero));
        Assert.Equal(1, facts.Retreats);
    }

    [Fact]
    public void A_step_may_answer_each_reply_of_an_earlier_one()
    {
        static StoryChoicePlan Choice(string id, string next, params string[] after) => new(id, next, after);
        var tale = new StoryPlan("t", AdventurerRank.F, new[]
        {
            new StoryStepPlan("order", new[] { Choice("knights", "end"), Choice("mages", "end") }),
            new StoryStepPlan("end", new[] { Choice("a", string.Empty, "knights"), Choice("b", string.Empty, "mages") }),
        });
        Assert.Empty(tale.Problems());
        Assert.NotEmpty((tale with { Steps = new[] { tale.Steps[0], tale.Steps[1] with { Choices = new[] { Choice("a", string.Empty, "knights") } } } }).Problems());
    }
}
