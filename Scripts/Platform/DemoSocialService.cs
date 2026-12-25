using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Simulation.Network;

namespace Isekai.Platform;

/// <summary>
/// Développement (<c>--demo-friends</c>) : des amis inventés, tous joignables sur cet ordinateur. Permet d'essayer et de
/// contrôler tout le parcours d'invitation sans plateforme, et prouve que le jeu ne dépend d'aucune.
/// </summary>
public sealed class DemoSocialService : ISocialService
{
    public const string Argument = "--demo-friends";

    private readonly VisitDoor _door = new();
    private readonly List<FriendInfo> _friends = new()
    {
        new("demo1", "Aldric", true, "Le Val aux Brumes"),
        new("demo2", "Maëlle", true),
        new("demo3", "Tao", false),
        new("demo4", "Ysoline aux Mille Lanternes", false),
    };

    public string NetworkName => "Amis d'essai";

    public DoorPolicy Door => _door.Policy;

    public string? LaunchedFor => null;

    public event Action<string>? VisitAsked;

    public IReadOnlyList<FriendInfo> Friends() => _friends;

    public string NameOf(string player) => _friends.FirstOrDefault(f => f.Id == player)?.Name ?? player;

    public Texture2D? Portrait(string player) => null;

    public void SetDoor(DoorPolicy policy, string world) => _door.Policy = policy;

    public bool Invite(string player)
    {
        _door.Invite(player);
        return true;
    }

    public void TurnAway(string player) => _door.TurnAway(player);

    public INetworkTransport? OpenDoor() => EnetTransport.Host(Tree, NetMessage.DefaultPort);

    public INetworkTransport? Visit(string player) => EnetTransport.Join(Tree, "127.0.0.1", NetMessage.DefaultPort);

    /// <summary>Fait comme si cet ami nous avait invités, et qu'on avait accepté.</summary>
    public void PretendInvited(string player) => VisitAsked?.Invoke(player);

    private static SceneTree Tree => (SceneTree)Engine.GetMainLoop();
}
