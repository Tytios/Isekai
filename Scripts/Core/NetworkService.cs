using System;
using Godot;
using Isekai.Simulation.Network;

namespace Isekai.Core;

/// <summary>Rôle de cette instance du jeu dans une partie à deux.</summary>
public enum NetRole
{
    /// <summary>Partie en solo.</summary>
    Offline,

    /// <summary>Héberge la partie : fait tourner le monde.</summary>
    Host,

    /// <summary>Invité : son héros marche dans le monde de l'hôte.</summary>
    Client,
}

/// <summary>
/// Transport du multijoueur à deux (§12) : ENet (UDP) de Godot, avec des paquets bruts portant les
/// messages de <see cref="NetCodec"/>. Ce service ne connaît rien au jeu : il ouvre ou rejoint une
/// partie, envoie et reçoit des messages, et signale arrivées et départs.
/// </summary>
/// <remarks>
/// Pourquoi des paquets bruts plutôt que les RPC de Godot : le protocole vit dans la simulation
/// (testé sans moteur) et pourra passer plus tard par Steam (sockets réseau Steam) sans toucher au
/// jeu. Godot s'occupe de la connexion, de la fiabilité et du sondage du réseau.
/// </remarks>
public sealed class NetworkService : IGameService
{
    private const string LogCategory = "Net";
    private readonly SceneTree _tree;
    private SceneMultiplayer? _multiplayer;

    public NetworkService(SceneTree tree) => _tree = tree;

    public NetRole Role { get; private set; } = NetRole.Offline;

    /// <summary>Vrai si la connexion (invité vers hôte) est établie.</summary>
    public bool IsConnected => _multiplayer?.MultiplayerPeer is { } peer && peer.GetConnectionStatus() == MultiplayerPeer.ConnectionStatus.Connected && Role != NetRole.Offline;

    /// <summary>Pourquoi la partie à deux s'est arrêtée : le menu le dit une fois, puis l'oublie.</summary>
    public string? Farewell { get; set; }

    /// <summary>Un message est arrivé (identifiant du pair émetteur, message).</summary>
    public event Action<long, NetMessage>? MessageReceived;

    /// <summary>Un invité vient de se connecter (côté hôte).</summary>
    public event Action<long>? PeerJoined;

    /// <summary>Un pair est parti (invité côté hôte, ou hôte côté invité : identifiant 1).</summary>
    public event Action<long>? PeerLeft;

    /// <summary>L'invité est connecté à l'hôte.</summary>
    public event Action? Connected;

    /// <summary>La connexion de l'invité a échoué.</summary>
    public event Action? ConnectionFailed;

    public void Initialize()
    {
        // Options de lancement : « --host » ou « --join=adresse[:port] ».
        foreach (string argument in OS.GetCmdlineUserArgs())
        {
            if (argument == "--host")
            {
                Host(NetMessage.DefaultPort);
            }
            else if (argument.StartsWith("--join=", StringComparison.Ordinal))
            {
                string target = argument["--join=".Length..];
                string[] parts = target.Split(':');
                Join(parts[0], parts.Length > 1 && int.TryParse(parts[1], out int port) ? port : NetMessage.DefaultPort);
            }
        }
    }

    public void Update(double delta)
    {
    }

    public void Shutdown() => Stop();

    /// <summary>Ouvre une partie à deux sur ce port.</summary>
    public bool Host(int port)
    {
        Stop();
        var peer = new ENetMultiplayerPeer();
        Error error = peer.CreateServer(port, 1);
        if (error != Error.Ok)
        {
            Log.Error(LogCategory, $"Impossible d'héberger sur le port {port} ({error}).");
            return false;
        }

        Attach(peer);
        Role = NetRole.Host;
        Log.Info(LogCategory, $"Partie hébergée sur le port {port}.");
        return true;
    }

    /// <summary>Rejoint la partie d'un hôte.</summary>
    public bool Join(string address, int port)
    {
        Stop();
        var peer = new ENetMultiplayerPeer();
        Error error = peer.CreateClient(address, port);
        if (error != Error.Ok)
        {
            Log.Error(LogCategory, $"Impossible de joindre {address}:{port} ({error}).");
            return false;
        }

        Attach(peer);
        Role = NetRole.Client;
        Log.Info(LogCategory, $"Connexion à {address}:{port}…");
        return true;
    }

    /// <summary>Envoie un message à un pair (côté invité : 1, l'hôte).</summary>
    /// <param name="peer">Destinataire.</param>
    /// <param name="message">Message.</param>
    /// <param name="reliable">Faux pour les instantanés : un instantané perdu est remplacé par le suivant.</param>
    public void Send(long peer, NetMessage message, bool reliable = true)
    {
        if (_multiplayer?.MultiplayerPeer is not { } transport || transport.GetConnectionStatus() != MultiplayerPeer.ConnectionStatus.Connected
            // Il vient de partir : ce qu'on avait à lui dire n'a plus d'importance.
            || Array.IndexOf(_multiplayer.GetPeers(), (int)peer) < 0)
        {
            return;
        }

        _multiplayer.SendBytes(NetCodec.Encode(message), (int)peer, reliable ? MultiplayerPeer.TransferModeEnum.Reliable : MultiplayerPeer.TransferModeEnum.UnreliableOrdered);
    }

    /// <summary>Ferme la partie à deux (retour au solo).</summary>
    public void Stop()
    {
        if (_multiplayer is not null)
        {
            _multiplayer.PeerPacket -= OnPacket;
            _multiplayer.PeerConnected -= OnPeerConnected;
            _multiplayer.PeerDisconnected -= OnPeerDisconnected;
            _multiplayer.ConnectedToServer -= OnConnected;
            _multiplayer.ConnectionFailed -= OnConnectionFailed;
            _multiplayer.ServerDisconnected -= OnServerDisconnected;
            _multiplayer.MultiplayerPeer?.Close();
            _multiplayer.MultiplayerPeer = new OfflineMultiplayerPeer();
            _multiplayer = null;
        }

        Role = NetRole.Offline;
    }

    private void Attach(ENetMultiplayerPeer peer)
    {
        _multiplayer = (SceneMultiplayer)_tree.GetMultiplayer();
        _multiplayer.MultiplayerPeer = peer;
        _multiplayer.PeerPacket += OnPacket;
        _multiplayer.PeerConnected += OnPeerConnected;
        _multiplayer.PeerDisconnected += OnPeerDisconnected;
        _multiplayer.ConnectedToServer += OnConnected;
        _multiplayer.ConnectionFailed += OnConnectionFailed;
        _multiplayer.ServerDisconnected += OnServerDisconnected;
    }

    private void OnPacket(long id, byte[] packet)
    {
        if (NetCodec.Decode(packet) is { } message)
        {
            MessageReceived?.Invoke(id, message);
        }
        else
        {
            Log.Warning(LogCategory, $"Paquet illisible reçu de {id} ({packet.Length} octets).");
        }
    }

    private void OnPeerConnected(long id)
    {
        if (Role == NetRole.Host)
        {
            Log.Info(LogCategory, $"Invité connecté ({id}).");
            PeerJoined?.Invoke(id);
        }
    }

    private void OnPeerDisconnected(long id)
    {
        Log.Info(LogCategory, $"Pair parti ({id}).");
        PeerLeft?.Invoke(id);
    }

    private void OnConnected()
    {
        Log.Info(LogCategory, "Connecté à l'hôte.");
        Connected?.Invoke();
    }

    private void OnConnectionFailed()
    {
        Log.Warning(LogCategory, "Connexion à l'hôte impossible.");
        Role = NetRole.Offline;
        ConnectionFailed?.Invoke();
    }

    private void OnServerDisconnected()
    {
        Log.Warning(LogCategory, "L'hôte a fermé la partie.");
        PeerLeft?.Invoke(1);
    }
}
