using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Isekai.Core;
using Steamworks;

namespace Isekai.Platform;

/// <summary>
/// Le fil par Steam : on appelle un joueur, pas une adresse. Steam traverse les box, chiffre, et garantit qui parle.
/// </summary>
/// <remarks>
/// Les appels et les départs arrivent par les annonces de Steam (<see cref="SteamAPI.RunCallbacks"/>, lancé par
/// <see cref="SteamPlatformService"/>) ; les messages se relèvent à chaque image (<see cref="Poll"/>).
/// </remarks>
public sealed class SteamTransport : INetworkTransport
{
    private const string LogCategory = "Steam";

    /// <summary>Une partie accueille un seul visiteur.</summary>
    private const int MaxGuests = 1;

    /// <summary>Messages relevés d'un coup.</summary>
    private const int Batch = 32;

    /// <summary>Raisons de fermeture données à l'autre ; Steam réserve cette plage aux jeux.</summary>
    private const int Bye = (int)ESteamNetConnectionEnd.k_ESteamNetConnectionEnd_App_Min;

    private readonly Func<CSteamID, bool>? _admits;
    private readonly HSteamListenSocket _door = HSteamListenSocket.Invalid;
    private readonly Dictionary<long, Line> _lines = new();
    private readonly Callback<SteamNetConnectionStatusChangedCallback_t> _statusChanged;
    private readonly IntPtr[] _inbox = new IntPtr[Batch];
    private long _nextPeer = INetworkTransport.HostPeer + 1;
    private bool _closed;

    /// <summary>Une liaison ouverte ou en train de s'ouvrir.</summary>
    private sealed class Line
    {
        public required HSteamNetConnection Connection { get; init; }

        public required CSteamID Player { get; init; }

        public bool Up { get; set; }

        /// <summary>Numéro du dernier message rapide reçu : un plus ancien arrivé après lui est périmé.</summary>
        public long LastQuick { get; set; }
    }

    private SteamTransport(Func<CSteamID, bool> admits)
    {
        _statusChanged = Callback<SteamNetConnectionStatusChangedCallback_t>.Create(OnStatusChanged);
        _admits = admits;
        _door = SteamNetworkingSockets.CreateListenSocketP2P(0, 0, null);
    }

    private SteamTransport(CSteamID host)
    {
        _statusChanged = Callback<SteamNetConnectionStatusChangedCallback_t>.Create(OnStatusChanged);
        var identity = default(SteamNetworkingIdentity);
        identity.SetSteamID(host);
        _lines[INetworkTransport.HostPeer] = new Line { Connection = SteamNetworkingSockets.ConnectP2P(ref identity, 0, 0, null), Player = host };
    }

    public event Action<long, byte[]>? Received;

    public event Action<long>? PeerJoined;

    public event Action<long>? PeerLeft;

    public event Action? Failed;

    public IReadOnlyCollection<long> Peers => _lines.Where(l => l.Value.Up).Select(l => l.Key).ToArray();

    /// <summary>Attend un visiteur.</summary>
    /// <param name="admits">Ce joueur peut-il entrer ?</param>
    public static SteamTransport? Host(Func<CSteamID, bool> admits)
    {
        var transport = new SteamTransport(admits);
        if (transport._door != HSteamListenSocket.Invalid)
        {
            return transport;
        }

        Log.Error(LogCategory, "Steam refuse d'ouvrir la partie.");
        transport.Close();
        return null;
    }

    /// <summary>Appelle un joueur.</summary>
    public static SteamTransport? Join(CSteamID host)
    {
        var transport = new SteamTransport(host);
        if (transport._lines[INetworkTransport.HostPeer].Connection != HSteamNetConnection.Invalid)
        {
            return transport;
        }

        Log.Error(LogCategory, "Steam refuse d'appeler ce joueur.");
        transport.Close();
        return null;
    }

    public void Send(long peer, byte[] bytes, bool reliable)
    {
        if (!_lines.TryGetValue(peer, out Line? line) || !line.Up)
        {
            return;
        }

        // Sans attendre d'autres messages à grouper : le jeu groupe déjà les siens.
        int flags = reliable ? Constants.k_nSteamNetworkingSend_ReliableNoNagle : Constants.k_nSteamNetworkingSend_UnreliableNoNagle;
        GCHandle pin = GCHandle.Alloc(bytes, GCHandleType.Pinned);
        try
        {
            EResult result = SteamNetworkingSockets.SendMessageToConnection(line.Connection, pin.AddrOfPinnedObject(), (uint)bytes.Length, flags, out _);
            if (result != EResult.k_EResultOK && reliable)
            {
                Log.Error(LogCategory, $"Message de {bytes.Length} octets non envoyé ({result}).");
            }
        }
        finally
        {
            pin.Free();
        }
    }

    public string? PlayerOf(long peer) => _lines.TryGetValue(peer, out Line? line) ? SteamSocialService.Text(line.Player) : null;

    public void Disconnect(long peer) => Drop(peer, tell: true);

    public void Poll()
    {
        // Un message peut faire raccrocher : on relit la liste à chaque fois au lieu de la parcourir.
        foreach (long peer in _lines.Keys.ToArray())
        {
            int count;
            do
            {
                count = 0;
                if (!_closed && _lines.TryGetValue(peer, out Line? line) && line.Up)
                {
                    count = SteamNetworkingSockets.ReceiveMessagesOnConnection(line.Connection, _inbox, Batch);
                    Read(peer, line, count);
                }
            }
            while (count == Batch);
        }
    }

    public void Close()
    {
        if (_closed)
        {
            return;
        }

        _closed = true;
        foreach (Line line in _lines.Values)
        {
            // « Linger » : ce qui vient d'être envoyé part avant de raccrocher (le visiteur y laisse sa trace).
            SteamNetworkingSockets.CloseConnection(line.Connection, Bye, "Partie fermée", bEnableLinger: true);
        }

        _lines.Clear();
        if (_door != HSteamListenSocket.Invalid)
        {
            SteamNetworkingSockets.CloseListenSocket(_door);
        }

        _statusChanged.Dispose();
    }

    private void Read(long peer, Line line, int count)
    {
        // D'abord tout copier et tout rendre à Steam : lire un message peut fermer la liaison.
        var messages = new List<byte[]>(Math.Max(0, count));
        for (int i = 0; i < count; i++)
        {
            SteamNetworkingMessage_t message = SteamNetworkingMessage_t.FromIntPtr(_inbox[i]);
            bool quick = (message.m_nFlags & Constants.k_nSteamNetworkingSend_Reliable) == 0;
            if (!quick || message.m_nMessageNumber > line.LastQuick)
            {
                line.LastQuick = quick ? message.m_nMessageNumber : line.LastQuick;
                var bytes = new byte[message.m_cbSize];
                Marshal.Copy(message.m_pData, bytes, 0, bytes.Length);
                messages.Add(bytes);
            }

            SteamNetworkingMessage_t.Release(_inbox[i]);
        }

        foreach (byte[] bytes in messages)
        {
            if (_closed)
            {
                return;
            }

            Received?.Invoke(peer, bytes);
        }
    }

    private void OnStatusChanged(SteamNetConnectionStatusChangedCallback_t change)
    {
        if (_closed)
        {
            return;
        }

        long peer = _lines.FirstOrDefault(l => l.Value.Connection == change.m_hConn).Key;
        switch (change.m_info.m_eState)
        {
            case ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_Connecting when peer == 0 && _admits is not null && change.m_info.m_hListenSocket == _door:
                Answer(change.m_hConn, change.m_info.m_identityRemote.GetSteamID());
                break;
            case ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_Connected when peer != 0 && !_lines[peer].Up:
                _lines[peer].Up = true;
                PeerJoined?.Invoke(peer);
                break;
            case ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_ClosedByPeer when peer != 0:
            case ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_ProblemDetectedLocally when peer != 0:
                Log.Info(LogCategory, $"Liaison terminée : {change.m_info.m_eEndReason} {change.m_info.m_szEndDebug}");
                // Ses derniers mots sont peut-être encore dans la boîte.
                if (_lines[peer] is { Up: true } line)
                {
                    int count = SteamNetworkingSockets.ReceiveMessagesOnConnection(line.Connection, _inbox, Batch);
                    Read(peer, line, count);
                }

                Drop(peer, tell: false);
                break;
        }
    }

    /// <summary>On frappe : qui est-ce ?</summary>
    private void Answer(HSteamNetConnection caller, CSteamID player)
    {
        bool welcome = _admits!(player) && _lines.Count < MaxGuests;
        if (!welcome || SteamNetworkingSockets.AcceptConnection(caller) != EResult.k_EResultOK)
        {
            SteamNetworkingSockets.CloseConnection(caller, Bye, "Porte fermée", bEnableLinger: false);
            Log.Info(LogCategory, "Un visiteur a été refusé.");
            return;
        }

        _lines[_nextPeer++] = new Line { Connection = caller, Player = player };
    }

    private void Drop(long peer, bool tell)
    {
        if (_closed || !_lines.Remove(peer, out Line? line))
        {
            return;
        }

        SteamNetworkingSockets.CloseConnection(line.Connection, Bye, tell ? "Raccompagné" : string.Empty, bEnableLinger: tell);
        if (line.Up)
        {
            PeerLeft?.Invoke(peer);
        }
        else if (_admits is null)
        {
            Failed?.Invoke();
        }
    }
}
