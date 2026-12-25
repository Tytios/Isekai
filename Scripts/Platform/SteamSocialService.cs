using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Simulation.Network;
using Steamworks;

namespace Isekai.Platform;

/// <summary>
/// Amis et invitations par Steam.
/// </summary>
/// <remarks>
/// <para>
/// Pas de salon (« lobby ») : on ne joue qu'à deux, et le statut enrichi de Steam suffit. L'hôte ouvert à ses amis y
/// écrit le lien de sa partie (clé <c>connect</c>) : Steam leur propose alors « Rejoindre la partie », et l'accueil du
/// jeu les liste. Une invitation envoie ce même lien, à une seule personne.
/// </para>
/// <para>
/// Le lien n'est pas un secret : c'est l'hôte qui vérifie, à l'arrivée, l'identité garantie par Steam
/// (<see cref="VisitDoor.Admits"/>).
/// </para>
/// </remarks>
public sealed class SteamSocialService : ISocialService
{
    private const string LinkKey = "connect";
    private const string WorldKey = "world";
    private readonly VisitDoor _door = new();
    private readonly Dictionary<string, Texture2D> _portraits = new();

    // Gardé en vie : Steam ne retient pas lui-même ceux qui l'écoutent.
    private readonly Callback<GameRichPresenceJoinRequested_t> _joinRequested;

    public SteamSocialService()
    {
        _joinRequested = Callback<GameRichPresenceJoinRequested_t>.Create(OnJoinRequested);
        // Le réseau de relais met quelques secondes à s'ouvrir : autant commencer tout de suite.
        SteamNetworkingUtils.InitRelayNetworkAccess();
        if (SteamApps.GetLaunchCommandLine(out string line, 1024) > 0)
        {
            LaunchedFor = VisitLink.Read(line);
        }
    }

    public string NetworkName => "Steam";

    public DoorPolicy Door => _door.Policy;

    public string? LaunchedFor { get; }

    public event Action<string>? VisitAsked;

    public IReadOnlyList<FriendInfo> Friends()
    {
        var friends = new List<FriendInfo>();
        AppId_t game = SteamUtils.GetAppID();
        for (int i = 0; i < SteamFriends.GetFriendCount(EFriendFlags.k_EFriendFlagImmediate); i++)
        {
            CSteamID friend = SteamFriends.GetFriendByIndex(i, EFriendFlags.k_EFriendFlagImmediate);
            if (SteamFriends.GetFriendPersonaState(friend) == EPersonaState.k_EPersonaStateOffline)
            {
                continue;
            }

            bool playing = SteamFriends.GetFriendGamePlayed(friend, out FriendGameInfo_t played) && played.m_gameID.AppID() == game;
            string id = Text(friend);
            // Avec l'identifiant de test de Valve, un autre jeu pourrait porter le même numéro : seul notre lien compte.
            bool open = playing && VisitLink.Read(SteamFriends.GetFriendRichPresence(friend, LinkKey)) == id;
            friends.Add(new FriendInfo(id, SteamFriends.GetFriendPersonaName(friend), playing, open ? SteamFriends.GetFriendRichPresence(friend, WorldKey) : null));
        }

        return friends;
    }

    public string NameOf(string player) => Id(player) is { } id ? SteamFriends.GetFriendPersonaName(id) : player;

    public Texture2D? Portrait(string player)
    {
        if (_portraits.TryGetValue(player, out Texture2D? known))
        {
            return known;
        }

        // Zéro ou moins : pas d'image, ou Steam la cherche encore ; on redemandera.
        if (Id(player) is not { } id || SteamFriends.GetMediumFriendAvatar(id) is not (> 0 and int image) || !SteamUtils.GetImageSize(image, out uint width, out uint height))
        {
            return null;
        }

        var pixels = new byte[width * height * 4];
        return SteamUtils.GetImageRGBA(image, pixels, pixels.Length)
            ? _portraits[player] = ImageTexture.CreateFromImage(Image.CreateFromData((int)width, (int)height, false, Image.Format.Rgba8, pixels))
            : null;
    }

    public void SetDoor(DoorPolicy policy, string world)
    {
        if (policy == DoorPolicy.Closed && world.Length == 0)
        {
            _door.Reset();
        }

        _door.Policy = policy;
        bool shown = policy == DoorPolicy.Friends;
        // Une valeur vide efface la clé.
        SteamFriends.SetRichPresence(WorldKey, shown ? world : string.Empty);
        SteamFriends.SetRichPresence(LinkKey, shown ? VisitLink.For(Text(SteamUser.GetSteamID())) : string.Empty);
    }

    public bool Invite(string player)
    {
        if (Id(player) is not { } id || !SteamFriends.InviteUserToGame(id, VisitLink.For(Text(SteamUser.GetSteamID()))))
        {
            return false;
        }

        _door.Invite(player);
        return true;
    }

    public void TurnAway(string player) => _door.TurnAway(player);

    public INetworkTransport? OpenDoor()
        => SteamTransport.Host(id => _door.Admits(Text(id), SteamFriends.HasFriend(id, EFriendFlags.k_EFriendFlagImmediate)));

    public INetworkTransport? Visit(string player) => Id(player) is { } id ? SteamTransport.Join(id) : null;

    private void OnJoinRequested(GameRichPresenceJoinRequested_t request)
    {
        if (VisitLink.Read(request.m_rgchConnect) is { } player && Id(player) is not null)
        {
            VisitAsked?.Invoke(player);
        }
    }

    internal static string Text(CSteamID id) => id.m_SteamID.ToString(CultureInfo.InvariantCulture);

    /// <summary>Un identifiant venu d'un lien peut être n'importe quoi : seul un vrai compte joueur passe.</summary>
    private static CSteamID? Id(string player)
        => ulong.TryParse(player, NumberStyles.None, CultureInfo.InvariantCulture, out ulong number) && new CSteamID(number) is var id && id.BIndividualAccount() && id.IsValid() ? id : null;
}
