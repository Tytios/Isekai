using System;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Town;
using Xunit;

namespace Isekai.Simulation.Tests;

public class MagicPathTests
{
    [Fact]
    public void Without_a_fragment_there_is_no_magic()
    {
        var magic = new MagicPath(new MagicRules());
        Assert.False(magic.Awakened);
        Assert.Equal(0, magic.SessionsLeft(1));
        Assert.Null(magic.Meditate(1, 1f));
        Assert.Null(magic.Capture());
    }

    [Fact]
    public void A_fragment_is_very_rare_but_bad_luck_ends()
    {
        int total = 0;
        int longest = 0;
        for (int seed = 0; seed < 300; seed++)
        {
            var random = new SeededRandom(seed);
            var magic = new MagicPath(new MagicRules());
            while (!magic.SearchFragment(random))
            {
                magic = new MagicPath(magic.Rules, magic.Capture());
            }

            total += magic.Searched;
            longest = Math.Max(longest, magic.Searched);
        }

        Assert.InRange(total / 300, 30, 70);
        Assert.True(longest < 220, $"{longest}");
    }

    [Fact]
    public void Awakening_gives_a_single_point_of_mana()
    {
        var magic = new MagicPath(new MagicRules());
        Assert.True(magic.Awaken());
        Assert.False(magic.Awaken());
        Assert.Equal((1, 1), (magic.Mana, magic.MaxMana));
    }

    [Fact]
    public void The_core_grows_at_most_once_a_day()
    {
        var magic = new MagicPath(new MagicRules { FirstManaStep = 50, ManaStepGrowth = 0 });
        magic.Awaken();
        for (int i = 0; i < 3; i++)
        {
            Assert.NotNull(magic.Meditate(1, 1f));
        }

        Assert.Null(magic.Meditate(1, 1f));
        Assert.Equal(2, magic.MaxMana);
        Assert.Equal(magic.NextStep, magic.Progress);

        // Le lendemain, le seuil déjà atteint cède à la première séance.
        Assert.Equal(1, magic.Meditate(2, 0.1f)!.ManaGained);
        Assert.Equal(3, magic.MaxMana);
    }

    [Fact]
    public void Casting_earns_magic_experience_until_a_master_listens()
    {
        var magic = new MagicPath(new MagicRules());
        magic.Awaken();
        Assert.False(magic.WorthyOfMaster);
        for (int i = 0; i < 11; i++)
        {
            magic.AfterCombat(0, 1);
        }

        Assert.Equal(0, magic.Mana);
        Assert.Equal(3, magic.Level);
        Assert.True(magic.WorthyOfMaster);
        magic.Rest();
        Assert.Equal(1, magic.Mana);
    }

    [Fact]
    public void The_path_survives_a_save()
    {
        var magic = new MagicPath(new MagicRules());
        magic.Awaken();
        magic.Meditate(4, 0.5f);
        var again = new MagicPath(new MagicRules(), magic.Capture());
        Assert.Equal((magic.MaxMana, magic.Progress, magic.Xp), (again.MaxMana, again.Progress, again.Xp));
        Assert.Equal(2, again.SessionsLeft(4));
        Assert.Equal(3, again.SessionsLeft(5));
    }

    [Fact]
    public void Following_the_breath_beats_holding_it()
    {
        // Le bon joueur anticipe un peu : il inspire tant que le cercle à suivre dépasse le sien.
        float good = Play(m => m.Target + (0.25f * MathF.Sin(m.Time / Meditation.Breath * MathF.Tau)) > m.Lungs);
        float idle = Play(_ => false);
        float stuck = Play(_ => true);
        Assert.True(good > 0.8f, $"bon souffle : {good}");
        Assert.True(idle < 0.4f, $"immobile : {idle}");
        Assert.True(stuck < 0.4f, $"retenu : {stuck}");
    }

    private static float Play(Func<Meditation, bool> player)
    {
        var session = new Meditation(1);
        while (!session.IsOver)
        {
            session.Advance(1f / 60f, player(session));
        }

        Assert.True(session.Thoughts > 0);
        return session.Quality;
    }

    [Fact]
    public void A_spell_costs_mana_only_to_those_who_count_it()
    {
        var spell = new CardDefinition { Id = "bolt", Name = "Trait", Cost = 1, MaxRange = 4, IsMagic = true, ManaCost = 1, Effects = new ICardEffect[] { new DamageEffect(1) } };
        var random = new SeededRandom(3);
        var hero = new Combatant(0, "Héros", "hero", Team.Players, 1, 20, 10, new HexCoord(-1, 0), new[] { spell, spell, spell }, random) { Mana = 1 };
        var foe = new Combatant(1, "Cible", "goblin", Team.Monsters, 1, 20, 10, new HexCoord(1, 0), new[] { spell, spell }, random);
        var session = new CombatSession(TestCards.OpenField(3), new[] { hero, foe }, new CombatRules(), random);
        session.Start();

        Assert.True(session.TryPlayCard(hero, hero.Cards.Hand[0], foe));
        Assert.Equal(0, hero.Mana);
        Assert.False(session.CanPlay(hero, hero.Cards.Hand[0]));
        Assert.False(session.TryPlayCard(hero, hero.Cards.Hand[0], foe));

        session.EndTurn(hero);
        Assert.True(session.TryPlayCard(foe, foe.Cards.Hand[0], hero));
        Assert.True(session.TryPlayCard(foe, foe.Cards.Hand[0], hero));
        Assert.Null(foe.Mana);
    }

    [Fact]
    public void The_hayloft_helps_the_penniless_without_replacing_a_bed()
    {
        var stamina = new Stamina(new FatigueRules(), 5);
        Assert.True(Inn.WorkForHayloft(stamina));
        Assert.Equal(40, stamina.Current);
        Assert.False(Inn.WorkForHayloft(stamina));
    }
}
