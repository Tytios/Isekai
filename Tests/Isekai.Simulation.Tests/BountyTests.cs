using Isekai.Simulation.Progression;
using Isekai.Simulation.Town;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>La prime annoncée est celle qu'on touche, mensonge compris.</summary>
public class BountyTests
{
    [Fact]
    public void ALieDiscovered_RaisesTheBountyShownAndPaid()
    {
        var quest = new QuestDefinition("goblins", "Un sac par nuit", string.Empty, QuestKind.Hunt, "goblin", 3, AdventurerRank.F, 30, 10, 5, 60) { TrueCount = 5, Reveal = "Deux autres." };
        var guild = new Guild(new[] { quest }, new[] { 20 });
        var bag = new Inventory();
        Assert.True(guild.Accept("goblins", bag, 0));
        Assert.Equal(30, guild.GoldOf(quest));

        for (int i = 0; i < 3; i++)
        {
            guild.RecordKill("goblin");
        }

        guild.DiscoverLies(bag);
        Assert.Equal(5, guild.CountOf(quest));
        Assert.Equal(50, guild.GoldOf(quest));

        guild.RecordKill("goblin");
        guild.RecordKill("goblin");
        Assert.Equal(50, guild.TurnIn("goblins", bag, 1)!.Gold);
        Assert.Equal(30, guild.GoldOf(quest));
    }
}
