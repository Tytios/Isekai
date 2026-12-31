using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.AI;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>Un loup hurle de loin ou pour couvrir sa fuite ; au contact, il mord.</summary>
public class HowlTests
{
    private static readonly CardDefinition Howl = new()
    {
        Id = "howl", Name = "Hurlement", Kind = CardKind.Skill, Cost = 4, MinRange = 1, MaxRange = 4, RequiresLineOfSight = false,
        Effects = new ICardEffect[] { new AddStatusCardEffect(TestCards.FearStatus, PileDestination.Hand) },
    };

    private static List<string> Turn(HexCoord wolfAt, int hp = 15)
    {
        Combatant hero = TestCards.Hero(HexCoord.Zero);
        var profile = new AiProfile { Instinct = true, PackTactics = true, StatusPreference = 2, FleeHealthRatio = 0.3f };
        var wolf = new Combatant(2, "Loup", "wolf", Team.Monsters, 4, 15, 10, wolfAt, new[] { TestCards.Bite, Howl }, new SeededRandom(2), profile, hp);
        CombatSession combat = TestCards.Start(TestCards.OpenField(), hero, wolf);
        var played = new List<string>();
        combat.Events.Subscribe<CardPlayedEvent>(e => played.Add(e.Card.Id));
        combat.EndTurn(hero);
        MonsterBrain.PlayTurn(combat, wolf);
        return played;
    }

    [Fact]
    public void At_contact_it_bites_and_never_howls()
    {
        List<string> played = Turn(new HexCoord(1, 0));
        Assert.Contains(TestCards.Bite.Id, played);
        Assert.DoesNotContain("howl", played);
    }

    [Fact]
    public void From_afar_it_may_howl() => Assert.Contains("howl", Turn(new HexCoord(4, 0)));

    [Fact]
    public void Running_away_it_covers_its_retreat() => Assert.Contains("howl", Turn(new HexCoord(1, 0), hp: 3));
}
