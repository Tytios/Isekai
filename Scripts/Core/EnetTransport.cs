using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Isekai.Core;

/// <summary>
/// Liaison directe par adresse IP (ENet de Godot, UDP). Sans plateforme : il faut connaître l'adresse et ouvrir le port.
/// </summary>
/// <remarks>Godot relève lui-même les messages, même quand l'arbre de scène est en pause.</remarks>
public sealed class EnetTransport : INetworkTransport
{
    private const string LogCategory = "Net";
    private readonly SceneMultiplayer _multiplayer;
    private readonly bool _hosting;

    private EnetTransport(SceneTree tree, ENetMultiplayerPeer peer, bool hosting)
    {
        _hosting = hosting;
        _multiplayer = (SceneMultiplayer)tree.GetMultiplayer();
        _multiplayer.MultiplayerPeer = peer;
        _multiplayer.PeerPacket += OnPacket;
        _multiplayer.PeerConnected += OnPeerConnected;
        _multiplayer.PeerDisconnected += OnPeerDisconnected;
        _multiplayer.ConnectionFailed += OnConnectionFailed;
        _multiplayer.ServerDisconnected += OnServerDisconnected;
    }

    public event Action<long, byte[]>? Received;

    public event Action<long>? PeerJoined;

    public event Action<long>? PeerLeft;

    public event Action? Failed;

    public IReadOnlyCollection<long> Peers => IsUp ? _multiplayer.GetPeers().Select(p => (long)p).ToArray() : Array.Empty<long>();

    private bool IsUp => _multiplayer.MultiplayerPeer is { } peer && peer.GetConnectionStatus() == MultiplayerPeer.ConnectionStatus.Connected;

    /// <summary>Attend un visiteur sur ce port (<c>null</c> : port occupé).</summary>
    public static EnetTransport? Host(SceneTree tree, int port)
    {
        var peer = new ENetMultiplayerPeer();
        Error error = peer.CreateServer(port, 1);
        if (error == Error.Ok)
        {
            Log.Info(LogCategory, $"Partie hébergée sur le port {port}.");
            return new EnetTransport(tree, peer, hosting: true);
        }

        Log.Error(LogCategory, $"Impossible d'héberger sur le port {port} ({error}).");
        return null;
    }

    /// <summary>Appelle cette adresse (<c>null</c> : adresse invalide).</summary>
    public static EnetTransport? Join(SceneTree tree, string address, int port)
    {
        var peer = new ENetMultiplayerPeer();
        Error error = peer.CreateClient(address, port);
        if (error == Error.Ok)
        {
            Log.Info(LogCategory, $"Connexion à {address}:{port}…");
            return new EnetTransport(tree, peer, hosting: false);
        }

        Log.Error(LogCategory, $"Impossible de joindre {address}:{port} ({error}).");
        return null;
    }

    public void Send(long peer, byte[] bytes, bool reliable)
        => _multiplayer.SendBytes(bytes, (int)peer, reliable ? MultiplayerPeer.TransferModeEnum.Reliable : MultiplayerPeer.TransferModeEnum.UnreliableOrdered);

    public string? PlayerOf(long peer) => null;

    public void Disconnect(long peer) => _multiplayer.DisconnectPeer((int)peer);

    public void Poll()
    {
    }

    public void Close()
    {
        _multiplayer.PeerPacket -= OnPacket;
        _multiplayer.PeerConnected -= OnPeerConnected;
        _multiplayer.PeerDisconnected -= OnPeerDisconnected;
        _multiplayer.ConnectionFailed -= OnConnectionFailed;
        _multiplayer.ServerDisconnected -= OnServerDisconnected;
        _multiplayer.MultiplayerPeer?.Close();
        _multiplayer.MultiplayerPeer = new OfflineMultiplayerPeer();
    }

    private void OnPacket(long id, byte[] packet) => Received?.Invoke(id, packet);

    private void OnPeerConnected(long id) => PeerJoined?.Invoke(id);

    private void OnPeerDisconnected(long id)
    {
        // Chez le visiteur, l'hôte qui part est déjà annoncé par « ServerDisconnected ».
        if (_hosting)
        {
            PeerLeft?.Invoke(id);
        }
    }

    private void OnConnectionFailed() => Failed?.Invoke();

    private void OnServerDisconnected() => PeerLeft?.Invoke(INetworkTransport.HostPeer);
}
