using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Platform;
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

/// <summary>Une partie à rejoindre.</summary>
/// <param name="Who">Chez qui, tel qu'on l'affiche.</param>
/// <param name="Connect">Appelle son jeu (<c>null</c> : impossible).</param>
public sealed record Visit(string Who, Func<INetworkTransport?> Connect);

/// <summary>
/// La partie à deux (§12) : ouvrir sa porte, frapper à celle d'un ami, échanger des messages (<see cref="NetCodec"/>).
/// </summary>
/// <remarks>
/// Ne connaît ni le jeu ni la plateforme. Les octets passent par un <see cref="INetworkTransport"/>, les amis et les
/// invitations par un <see cref="ISocialService"/> : changer de plateforme, c'est en écrire deux autres.
/// </remarks>
public sealed class NetworkService : IGameService
{
    private const string LogCategory = "Net";

    /// <summary>Temps (s) laissé à celui qu'on raccompagne pour ranger ses affaires (il envoie ce qu'il a fait ici).</summary>
    private const double GraceSeconds = 1.5;

    private readonly SceneTree _tree;
    private INetworkTransport? _transport;

    public NetworkService(SceneTree tree, ISocialService? social)
    {
        _tree = tree;
        Social = social;
    }

    /// <summary>Les amis et les invitations de la plateforme (<c>null</c> : pas de plateforme).</summary>
    public ISocialService? Social { get; }

    public NetRole Role { get; private set; } = NetRole.Offline;

    /// <summary>Vrai si la connexion (invité vers hôte) est établie.</summary>
    public bool IsConnected => Role != NetRole.Offline && _transport is { Peers.Count: > 0 };

    /// <summary>Quelqu'un joue avec nous : le jeu ne peut plus se mettre en pause.</summary>
    public bool HasCompany => IsConnected;

    /// <summary>Qui est chez nous.</summary>
    public IReadOnlyList<(long Peer, string Name)> Guests => Role == NetRole.Host && _transport is { } transport
        ? transport.Peers.Select(p => (p, transport.PlayerOf(p) is { } id ? Social?.NameOf(id) ?? "Ton ami" : "Ton ami")).ToList()
        : Array.Empty<(long, string)>();

    /// <summary>Pourquoi la partie à deux s'est arrêtée : le menu le dit une fois, puis l'oublie.</summary>
    public string? Farewell { get; set; }

    /// <summary>Un ami nous attend, et on a dit oui sur la plateforme ; reste à choisir avec quel personnage.</summary>
    public Visit? Invitation { get; set; }

    /// <summary>La partie à rejoindre au prochain départ en exploration : tout est choisi.</summary>
    public Visit? NextVisit { get; set; }

    /// <summary>Un message est arrivé (identifiant du pair émetteur, message).</summary>
    public event Action<long, NetMessage>? MessageReceived;

    /// <summary>Un pair est parti (invité côté hôte, ou hôte côté invité : identifiant 1).</summary>
    public event Action<long>? PeerLeft;

    /// <summary>La connexion de l'invité a échoué.</summary>
    public event Action? ConnectionFailed;

    /// <summary>On vient d'ouvrir ou de fermer sa porte.</summary>
    public event Action? RoleChanged;

    public void Initialize()
    {
        string[] arguments = OS.GetCmdlineUserArgs();
        if (Social is { } social)
        {
            social.VisitAsked += id => Invitation = VisitTo(id);
            // Invitation acceptée alors que le jeu était fermé : c'est elle qui l'a lancé.
            if ((VisitLink.Read(string.Join(' ', arguments)) ?? social.LaunchedFor) is { } host)
            {
                bool straight = arguments.Any(a => a.StartsWith("--start=", StringComparison.Ordinal));
                Invitation = straight ? null : VisitTo(host);
                NextVisit = straight ? VisitTo(host) : null;
            }
        }

        // Options de lancement : « --host » ou « --join=adresse[:port] ».
        foreach (string argument in arguments)
        {
            if (argument == "--host")
            {
                Host(NetMessage.DefaultPort);
            }
            else if (argument.StartsWith("--join=", StringComparison.Ordinal))
            {
                Join(VisitTo(argument["--join=".Length..], NetMessage.DefaultPort));
            }
        }
    }

    public void Update(double delta) => _transport?.Poll();

    public void Shutdown() => Stop();

    // ───────────────────────────── Recevoir ─────────────────────────────

    /// <summary>Choisit qui peut entrer par la plateforme ; ouvre la porte s'il le faut.</summary>
    /// <param name="policy">Qui peut entrer.</param>
    /// <param name="world">Le nom du monde, montré aux amis si la porte leur est ouverte.</param>
    public bool SetDoor(DoorPolicy policy, string world)
    {
        if (Social is not { } social || Role == NetRole.Client)
        {
            return false;
        }

        if (Role == NetRole.Offline && policy != DoorPolicy.Closed && !Open(social.OpenDoor()))
        {
            return false;
        }

        social.SetDoor(policy, world);
        Log.Info(LogCategory, $"Porte : {policy}.");
        return true;
    }

    /// <summary>Invite un ami de la plateforme.</summary>
    public bool Invite(string player, string world)
        => Social is { } social && (social.Door != DoorPolicy.Closed && Role == NetRole.Host || SetDoor(DoorPolicy.InviteOnly, world)) && social.Invite(player);

    /// <summary>Attend un ami sur ce port, sans plateforme.</summary>
    public bool Host(int port)
    {
        Stop();
        return Open(EnetTransport.Host(_tree, port));
    }

    /// <summary>Raccompagne un visiteur. Il range ses affaires de lui-même ; s'il traîne, on ferme la porte.</summary>
    public void TurnAway(long peer)
    {
        if (Role != NetRole.Host || _transport is not { } transport)
        {
            return;
        }

        if (transport.PlayerOf(peer) is { } player)
        {
            Social?.TurnAway(player);
        }

        Send(peer, new FarewellMessage());
        _tree.CreateTimer(GraceSeconds, processAlways: true, processInPhysics: false, ignoreTimeScale: true).Timeout += () =>
        {
            if (_transport == transport && transport.Peers.Contains(peer))
            {
                transport.Disconnect(peer);
            }
        };
    }

    // ───────────────────────────── Rejoindre ─────────────────────────────

    /// <summary>La partie d'un ami de la plateforme.</summary>
    public Visit VisitTo(string player) => new(Social?.NameOf(player) ?? player, () => Social?.Visit(player));

    /// <summary>La partie à cette adresse (« IP » ou « IP:port »).</summary>
    public Visit VisitTo(string address, int defaultPort)
    {
        string[] parts = address.Trim().Split(':');
        int port = parts.Length > 1 && int.TryParse(parts[1], out int given) ? given : defaultPort;
        return new Visit("ton ami", () => parts[0].Length == 0 ? null : EnetTransport.Join(_tree, parts[0], port));
    }

    /// <summary>Appelle le jeu de l'ami. Faux si l'appel n'a pas pu partir.</summary>
    public bool Join(Visit visit)
    {
        Stop();
        if (visit.Connect() is not { } transport)
        {
            return false;
        }

        Attach(transport, NetRole.Client);
        return true;
    }

    // ───────────────────────────── Échanger ─────────────────────────────

    /// <summary>Envoie un message à un pair (côté invité : 1, l'hôte).</summary>
    /// <param name="peer">Destinataire.</param>
    /// <param name="message">Message.</param>
    /// <param name="reliable">Faux pour les instantanés : un instantané perdu est remplacé par le suivant.</param>
    public void Send(long peer, NetMessage message, bool reliable = true)
    {
        // S'il vient de partir, ce qu'on avait à lui dire n'a plus d'importance.
        if (_transport is { } transport && transport.Peers.Contains(peer))
        {
            transport.Send(peer, NetCodec.Encode(message), reliable);
        }
    }

    /// <summary>Ferme la partie à deux (retour au solo).</summary>
    public void Stop()
    {
        if (_transport is { } transport)
        {
            _transport = null;
            transport.Received -= OnReceived;
            transport.PeerJoined -= OnPeerJoined;
            transport.PeerLeft -= OnPeerLeft;
            transport.Failed -= OnFailed;
            transport.Close();
            Social?.SetDoor(DoorPolicy.Closed, string.Empty);
        }

        ChangeRole(NetRole.Offline);
    }

    private bool Open(INetworkTransport? transport)
    {
        if (transport is null)
        {
            return false;
        }

        Attach(transport, NetRole.Host);
        return true;
    }

    private void Attach(INetworkTransport transport, NetRole role)
    {
        _transport = transport;
        transport.Received += OnReceived;
        transport.PeerJoined += OnPeerJoined;
        transport.PeerLeft += OnPeerLeft;
        transport.Failed += OnFailed;
        ChangeRole(role);
    }

    private void ChangeRole(NetRole role)
    {
        if (Role != role)
        {
            Role = role;
            RoleChanged?.Invoke();
        }
    }

    private void OnReceived(long peer, byte[] bytes)
    {
        if (NetCodec.Decode(bytes) is { } message)
        {
            MessageReceived?.Invoke(peer, message);
        }
        else
        {
            Log.Warning(LogCategory, $"Paquet illisible reçu de {peer} ({bytes.Length} octets).");
        }
    }

    private void OnPeerJoined(long peer) => Log.Info(LogCategory, Role == NetRole.Host ? $"Invité connecté ({peer})." : "Connecté à l'hôte.");

    private void OnPeerLeft(long peer)
    {
        Log.Info(LogCategory, Role == NetRole.Host ? $"Invité parti ({peer})." : "L'hôte a fermé la partie.");
        PeerLeft?.Invoke(peer);
    }

    private void OnFailed()
    {
        Log.Warning(LogCategory, "Connexion à l'hôte impossible.");
        ConnectionFailed?.Invoke();
    }
}
