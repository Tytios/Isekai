using System.Collections.Generic;
using System.Text;
using Isekai.Simulation.Network;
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
