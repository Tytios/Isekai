using Isekai.Simulation.Network;
using Xunit;

namespace Isekai.Simulation.Tests;

/// <summary>Qui peut entrer dans la partie, et le lien d'une invitation.</summary>
public class VisitDoorTests
{
    [Fact]
    public void ClosedDoor_OpensOnlyForTheInvited()
    {
        var door = new VisitDoor();
        Assert.False(door.Admits("ann", isFriend: true));

        door.Invite("ann");

        Assert.Equal(DoorPolicy.InviteOnly, door.Policy);
        Assert.True(door.Admits("ann", isFriend: true));
        Assert.False(door.Admits("bob", isFriend: true));
    }

    [Fact]
    public void FriendsDoor_LetsFriendsIn_NotStrangers()
    {
        var door = new VisitDoor { Policy = DoorPolicy.Friends };
        Assert.True(door.Admits("ann", isFriend: true));
        Assert.False(door.Admits("inconnu", isFriend: false));
    }

    [Fact]
    public void ClosingTheDoor_StopsTheInvitedToo()
    {
        var door = new VisitDoor();
        door.Invite("ann");
        door.Policy = DoorPolicy.Closed;
        Assert.False(door.Admits("ann", isFriend: true));
    }

    [Fact]
    public void TurnedAway_ComesBackOnlyIfInvitedAgain()
    {
        var door = new VisitDoor { Policy = DoorPolicy.Friends };
        door.TurnAway("ann");
        Assert.False(door.Admits("ann", isFriend: true));
        door.Invite("ann");
        Assert.True(door.Admits("ann", isFriend: true));
        Assert.Equal(DoorPolicy.Friends, door.Policy);
        door.Reset();
        Assert.False(door.IsInvited("ann"));
        Assert.Equal(DoorPolicy.Closed, door.Policy);
    }

    [Theory]
    [InlineData("++ --visit=76561190000000001", "76561190000000001")]
    [InlineData("--offline --visit=demo2", "demo2")]
    [InlineData("--visit=", null)]
    [InlineData("--visit=../x", null)]
    [InlineData("--visite=12", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Link_ReadsOnlyAPlayer(string? text, string? player) => Assert.Equal(player, VisitLink.Read(text));

    [Fact]
    public void Link_RoundTrips() => Assert.Equal("76561190000000001", VisitLink.Read(VisitLink.For("76561190000000001")));
}
