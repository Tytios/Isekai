using System.Collections.Generic;
using System.Linq;
using System.Text;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Living;
using Isekai.Simulation.Network;
using Isekai.Simulation.Progression;
using Isekai.Simulation.World;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>Protocole du jeu à deux : encodage et règles d'admission.</summary>
public class CoopProtocolTests
{
    private static readonly HelloMessage Hello = new(NetMessage.Version, "Invité", 3, 34, 30, 10, new List<string> { "sword_straight_strike", "sword_parry" });

    [Fact]
    public void Messages_RoundTrip_WithTheirType()
    {
        var snapshot = new SnapshotMessage(12.5, 9.25, new List<NetEntity>
        {
            new(1, NetEntityKind.Hero, "hero", "Héros", 0, 0, 30, 2, false),
            new(7, NetEntityKind.Monster, "wolf", "Loup le Redouté", 3, -2, 18, 4, true),
        });

        var hello = Assert.IsType<HelloMessage>(NetCodec.Decode(NetCodec.Encode(Hello)));
        Assert.Equal(Hello.Deck, hello.Deck);
        Assert.Equal(Hello with { Deck = hello.Deck }, hello);
        var decoded = Assert.IsType<SnapshotMessage>(NetCodec.Decode(NetCodec.Encode(snapshot)));
        Assert.Equal(snapshot.Entities, decoded.Entities);
        Assert.Equal(new PositionMessage(4, 5, 20), NetCodec.Decode(NetCodec.Encode(new PositionMessage(4, 5, 20))));
        Assert.IsType<CombatReportMessage>(NetCodec.Decode(NetCodec.Encode(new CombatReportMessage("Victoire", true, 12, 30, false))));
    }

    [Fact]
    public void Descent_DigsTheSameRooms_OnBothMachines()
    {
        var dens = new[]
        {
            new DenAddress("old_mine", DenStyle.Garrison, Crowds: new List<int> { 2, 0, 3, 1 }),
            new DenAddress(null, DenStyle.Bandits, Number: 3, Strength: 7),
        };
        foreach (DenAddress den in dens)
        {
            var sent = Assert.IsType<DescentMessage>(NetCodec.Decode(NetCodec.Encode(new DescentMessage(den, "Lieu", "Hôte", 4, -2))));
            DenPlan here = DenPlan.At(1234, den), there = DenPlan.At(1234, sent.Den!);
            Assert.Equal(here.Pieces, there.Pieces);
            Assert.Equal(here.Props, there.Props);
            Assert.Equal(here.Rooms.Select(r => (r.Center, r.Radius, r.Guards.Count)), there.Rooms.Select(r => (r.Center, r.Radius, r.Guards.Count)));
        }

        DenPlan known = DenPlan.For(1234, 3, 7);
        Assert.Equal(known.Pieces, DenPlan.At(1234, dens[1]).Pieces);
        Assert.Null(Assert.IsType<DescentMessage>(NetCodec.Decode(NetCodec.Encode(new DescentMessage(null)))).Den);
    }

    [Fact]
    public void Below_Messages_RoundTrip()
    {
        var walk = new DelverMessage(1.5f, -8.25f, 0.4f, HeroPace.Crouching, 21);
        Assert.Equal(walk, NetCodec.Decode(NetCodec.Encode(walk)));
        Assert.Equal(new FollowMessage(true), NetCodec.Decode(NetCodec.Encode(new FollowMessage(true))));
        Assert.Equal(new StrikeMessage(12), NetCodec.Decode(NetCodec.Encode(new StrikeMessage(12))));
        var figure = new DenFigure(9, NetEntityKind.Monster, "goblin", "Gobelin", 1, 2, 3, 4, "Sit_Doze", 0.5f, false, true);
        var snapshot = Assert.IsType<DenSnapshotMessage>(NetCodec.Decode(NetCodec.Encode(new DenSnapshotMessage(new List<DenFigure> { figure }, true))));
        Assert.True(snapshot.Fighting);
        Assert.Equal(figure, Assert.Single(snapshot.Figures));
        var report = Assert.IsType<CombatReportMessage>(NetCodec.Decode(NetCodec.Encode(new CombatReportMessage("Gagné", true, 9, 12, false,
            Loot: new Dictionary<string, int> { ["bone"] = 2 }, Cards: new Dictionary<string, CardReward> { ["sword_parry"] = new(5, 2, 1) }))));
        Assert.Equal(2, report.Loot!["bone"]);
        Assert.Equal(new CardReward(5, 2, 1), report.Cards!["sword_parry"]);
        Assert.Equal(7, Assert.IsType<SpoilsMessage>(NetCodec.Decode(NetCodec.Encode(new SpoilsMessage("Coffre", new Dictionary<string, int>(), 7)))).Copper);
    }

    [Fact]
    public void Guest_FollowsOnlyFromTheEntrance()
    {
        var gate = new HexCoord(5, -3);
        Assert.True(CoopRules.CanFollow(gate, gate));
        Assert.True(CoopRules.CanFollow(gate + new HexCoord(CoopRules.JoinRange, 0), gate));
        Assert.False(CoopRules.CanFollow(gate + new HexCoord(CoopRules.JoinRange + 1, 0), gate));
    }

    [Theory]
    [InlineData(25, 2, 13, 12)]
    [InlineData(1, 2, 1, 0)]
    [InlineData(0, 2, 0, 0)]
    public void Coins_AreSplitEvenly_AndNoneIsLost(int copper, int sharers, int first, int second)
        => Assert.Equal(new[] { first, second }, LootSplit.Coins(copper, sharers));

    [Fact]
    public void Garbage_IsIgnored()
    {
        Assert.Null(NetCodec.Decode(Encoding.UTF8.GetBytes("pas du json")));
        Assert.Null(NetCodec.Decode(Encoding.UTF8.GetBytes("{\"k\":\"inconnu\"}")));
    }

    [Fact]
    public void Host_AdmitsOneGuest_OfTheSameVersion()
    {
        Assert.True(CoopRules.Admit(Hello, 0).Accepted);
        Assert.False(CoopRules.Admit(Hello, 1).Accepted);
        Assert.False(CoopRules.Admit(Hello with { ProtocolVersion = 99 }, 0).Accepted);
        Assert.False(CoopRules.Admit(Hello with { Deck = new List<string>() }, 0).Accepted);
    }
}
