using System;
using System.Linq;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Town;
using Xunit;

namespace Isekai.Simulation.Tests;

public class CareerTests
{
    private static readonly CardDefinition Attack = new() { Id = "a", Name = "A" };
    private static readonly CardDefinition Guard = new() { Id = "g", Name = "G", Kind = CardKind.Skill };
    private static readonly CardDefinition Heal = new() { Id = "h", Name = "H", Kind = CardKind.Skill, Effects = new ICardEffect[] { new HealEffect(4) } };

    private static void Play(Career career, string family, CardDefinition card, int times)
    {
        for (int i = 0; i < times; i++)
        {
            career.Record(family, card);
        }
    }

    [Fact]
    public void The_guild_waits_before_giving_a_name()
    {
        var career = new Career();
        Assert.Equal("Non classé", career.Title);
        Play(career, "bow", Attack, 5);
        Assert.Null(career.Dominant);
        Assert.False(career.LeansTo(AdventurerRole.Archer));
        Play(career, "bow", Attack, 10);
        Assert.Equal(AdventurerRole.Archer, career.Dominant);
        Assert.True(career.LeansTo(AdventurerRole.Archer));
    }

    [Fact]
    public void Changing_style_changes_the_card()
    {
        var career = new Career();
        Play(career, "sword", Attack, 300);
        Assert.Equal(AdventurerRole.Warrior, career.Dominant);
        Play(career, "magic", Attack, 150);
        Assert.Equal(AdventurerRole.Mage, career.Dominant);
        Assert.True(career.Total <= Career.Memory + 0.01f);
    }

    [Fact]
    public void Healing_and_guarding_count_whatever_the_weapon()
    {
        var career = new Career();
        Play(career, string.Empty, Heal, 14);
        Assert.Equal(AdventurerRole.Healer, career.Dominant);
        var guardian = new Career();
        Play(guardian, "shield", Guard, 8);
        Play(guardian, "sword", Guard, 8);
        Assert.Equal(AdventurerRole.Guardian, guardian.Dominant);
    }

    [Fact]
    public void A_bit_of_everything_is_versatile_and_survives_a_save()
    {
        var career = new Career();
        Play(career, "sword", Attack, 10);
        Play(career, "bow", Attack, 10);
        Play(career, "dagger", Attack, 10);
        var again = new Career(career.Capture());
        Assert.Equal("Polyvalent", again.Title);
        Assert.True(again.LeansTo(AdventurerRole.Archer));
        Assert.Equal(1f, Career.Roles.Sum(again.Share), 3);
    }

    [Fact]
    public void The_board_of_groups_changes_every_day_only()
    {
        Quarry[] species = { new("wolf", "Loup", 4), new("goblin", "Gobelin", 1), new("dragon", "Dragon", 40) };
        var today = PartyRequests.ForDay(3, 11, 2, species);
        Assert.Equal(PartyRequests.PerDay, today.Count);
        Assert.Equal(today.Select(r => (r.Role, r.QuarryId, r.Bearing)), PartyRequests.ForDay(3, 11, 2, species).Select(r => (r.Role, r.QuarryId, r.Bearing)));
        Assert.NotEqual(today.Select(r => r.Bearing), PartyRequests.ForDay(4, 11, 2, species).Select(r => r.Bearing));
        Assert.Equal(today.Count, today.Select(r => r.Role).Distinct().Count());
        Assert.All(today, r =>
        {
            Assert.NotEqual("dragon", r.QuarryId);
            Assert.DoesNotContain(r.Role, r.Companions);
            Assert.True(r.Copper > 0);
        });
        Assert.Empty(PartyRequests.ForDay(3, 11, 2, Array.Empty<Quarry>()));
    }
}
