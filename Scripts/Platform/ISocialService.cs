using System;
using System.Collections.Generic;
using Godot;
using Isekai.Core;
using Isekai.Simulation.Network;

namespace Isekai.Platform;

/// <summary>Un ami connecté sur la plateforme.</summary>
/// <param name="Id">Son identifiant (lettres et chiffres).</param>
/// <param name="Name">Son pseudonyme.</param>
/// <param name="Playing">Il est dans notre jeu.</param>
/// <param name="World">Sa porte est ouverte aux amis : le nom de son monde.</param>
public sealed record FriendInfo(string Id, string Name, bool Playing, string? World = null);

/// <summary>
/// Les amis d'une plateforme : les voir, les inviter, se relier à eux. Steam n'est qu'une façon de faire
/// (<see cref="SteamSocialService"/>) ; une autre plateforme n'a qu'à remplir ce contrat et son
/// <see cref="INetworkTransport"/>.
/// </summary>
public interface ISocialService
{
    /// <summary>Le nom à montrer (« Steam »).</summary>
    string NetworkName { get; }

    /// <summary>Qui peut entrer en ce moment.</summary>
    DoorPolicy Door { get; }

    /// <summary>Une invitation a lancé le jeu : chez qui aller.</summary>
    string? LaunchedFor { get; }

    /// <summary>On vient d'accepter l'invitation de ce joueur, ou de choisir de le rejoindre, depuis la plateforme.</summary>
    event Action<string>? VisitAsked;

    /// <summary>Les amis connectés.</summary>
    IReadOnlyList<FriendInfo> Friends();

    string NameOf(string player);

    /// <summary>Son image (<c>null</c> : aucune, ou pas encore arrivée).</summary>
    Texture2D? Portrait(string player);

    /// <summary>Change qui peut entrer, et le fait savoir aux amis s'ils le peuvent.</summary>
    void SetDoor(DoorPolicy policy, string world);

    /// <summary>Envoie une invitation, et laisse entrer celui qui la reçoit.</summary>
    bool Invite(string player);

    /// <summary>Ce joueur ne revient que s'il est invité de nouveau.</summary>
    void TurnAway(string player);

    /// <summary>Attend les visiteurs.</summary>
    INetworkTransport? OpenDoor();

    /// <summary>Appelle le jeu de ce joueur.</summary>
    INetworkTransport? Visit(string player);
}
