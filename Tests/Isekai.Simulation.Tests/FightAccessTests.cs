using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Common;
using Isekai.Simulation.Progression;
using Isekai.Simulation.World;
using Xunit;

namespace Isekai.Simulation.Tests;

public class FightAccessTests
{
    [Theory]
    [InlineData(false, 0, true, 5f, FightAccess.Open)]
    [InlineData(false, 0, true, 20f, FightAccess.TooFar)]
    [InlineData(false, 0, false, 5f, FightAccess.Exhausted)]
    [InlineData(false, -50, true, 5f, FightAccess.Refused)]
    [InlineData(false, -49, true, 5f, FightAccess.Open)]
    [InlineData(true, 80, true, 5f, FightAccess.Engaged)]
    public void TheSign_SaysWhatTheKeyWillDo(bool started, int mood, bool canFight, float distance, FightAccess expected)
        => Assert.Equal(expected, FightDoor.Of(started, mood, canFight, distance, 11f));

    [Fact]
    public void Loot_IsDrawnPieceByPiece_AndNothingIsLost()
    {
        var loot = new Dictionary<string, int> { ["wolf_pelt"] = 400, ["wolf_fang"] = 1 };
        IReadOnlyList<SortedDictionary<string, int>> shares = LootSplit.Among(loot, 4, new SeededRandom(3));

        Assert.Equal(4, shares.Count);
        Assert.Equal(400, shares.Sum(s => s.GetValueOrDefault("wolf_pelt")));
        Assert.Equal(1, shares.Sum(s => s.GetValueOrDefault("wolf_fang")));
        Assert.All(shares, s => Assert.InRange(s["wolf_pelt"], 70, 130));
    }

    [Fact]
    public void Alone_TheHeroKeepsEverything()
        => Assert.Equal(3, LootSplit.Among(new Dictionary<string, int> { ["slime_jelly"] = 3 }, 1, new SeededRandom(1))[0]["slime_jelly"]);
}
