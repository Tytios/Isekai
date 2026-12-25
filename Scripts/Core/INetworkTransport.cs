using System;
using System.Collections.Generic;

namespace Isekai.Core;

/// <summary>
/// Le fil entre les deux jeux : il porte des octets d'un ordinateur à l'autre, et rien d'autre. Une plateforme = une
/// implémentation (<see cref="EnetTransport"/> par adresse IP, <c>SteamTransport</c> par Steam).
/// </summary>
/// <remarks>
/// Un transport est ouvert dès sa création et ne sert qu'une fois. Chez l'hôte, chaque visiteur a un numéro ; chez le
/// visiteur, l'hôte est toujours le numéro <see cref="HostPeer"/>.
/// </remarks>
public interface INetworkTransport
{
    /// <summary>Le numéro de l'hôte, vu par ses visiteurs.</summary>
    const long HostPeer = 1;

    /// <summary>Ceux qui sont au bout du fil en ce moment.</summary>
    IReadOnlyCollection<long> Peers { get; }

    /// <summary>Des octets sont arrivés.</summary>
    event Action<long, byte[]>? Received;

    /// <summary>Quelqu'un est au bout du fil (chez le visiteur : l'hôte a répondu).</summary>
    event Action<long>? PeerJoined;

    /// <summary>Il n'y est plus.</summary>
    event Action<long>? PeerLeft;

    /// <summary>L'hôte n'a jamais répondu, ou refuse.</summary>
    event Action? Failed;

    /// <summary>Envoie des octets.</summary>
    /// <param name="peer">À qui.</param>
    /// <param name="bytes">Quoi.</param>
    /// <param name="reliable">Faux : peut se perdre, mais n'arrive jamais après un plus récent.</param>
    void Send(long peer, byte[] bytes, bool reliable);

    /// <summary>L'identifiant de ce joueur sur la plateforme (<c>null</c> : la plateforme n'en a pas).</summary>
    string? PlayerOf(long peer);

    /// <summary>Raccroche au nez d'un seul.</summary>
    void Disconnect(long peer);

    /// <summary>Relève les messages, à chaque image.</summary>
    void Poll();

    /// <summary>Raccroche pour de bon.</summary>
    void Close();
}
