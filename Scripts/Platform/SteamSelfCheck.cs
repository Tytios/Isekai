using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Isekai.Core;
using Isekai.Simulation.Network;
using Steamworks;

namespace Isekai.Platform;

/// <summary>
/// Contrôle du module Steam avec le vrai Steam (<c>--probe=steam</c>) : amis, images, porte, puis un appel à soi-même.
/// </summary>
/// <remarks>
/// N'envoie rien à personne et n'écrit aucun nom. Hors de « verifier.bat » : il faut Steam lancé et connecté. Steam
/// autorise un joueur à s'appeler lui-même dans un seul jeu ; tout le reste du chemin est le vrai.
/// </remarks>
public static class SteamSelfCheck
{
    /// <summary>Lance le contrôle.</summary>
    /// <param name="social">Les amis de la plateforme.</param>
    /// <param name="check">Reçoit chaque résultat.</param>
    /// <param name="wait">Attend l'image suivante.</param>
    public static async Task Run(ISocialService? social, Action<bool, string> check, Func<Task> wait)
    {
        check(social is SteamSocialService, "Steam n'est pas là");
        if (social is not SteamSocialService)
        {
            return;
        }

        IReadOnlyList<FriendInfo> friends = social.Friends();
        // Les images arrivent quand Steam les a.
        await Until(() => friends.All(f => social.Portrait(f.Id) is not null), wait, 8);
        Log.Info("Steam", $"{friends.Count} ami(s) connecté(s), {friends.Count(f => social.Portrait(f.Id) is not null)} image(s), {friends.Count(f => f.Playing)} avec ce numéro de jeu.");
        check(friends.All(f => f.Name.Length > 0 && VisitLink.Read(VisitLink.For(f.Id)) == f.Id), "un ami sans nom, ou au lien illisible");
        check(friends.Count == 0 || friends.Any(f => social.Portrait(f.Id) is not null), "aucune image d'ami");
        check(social.Visit("12") is null, "un faux joueur passe pour un vrai");

        CSteamID me = SteamUser.GetSteamID();
        // Porte fermée : on doit être refusé.
        await Call(me, admitted: false, check, wait);
        await Call(me, admitted: true, check, wait);
    }

    private static async Task Call(CSteamID me, bool admitted, Action<bool, string> check, Func<Task> wait)
    {
        SteamTransport? host = SteamTransport.Host(_ => admitted);
        SteamTransport? guest = host is null ? null : SteamTransport.Join(me);
        check(host is not null && guest is not null, "Steam n'ouvre pas la liaison");
        if (host is null || guest is null)
        {
            host?.Close();
            return;
        }

        bool failed = false;
        var atHost = new List<byte[]>();
        var atGuest = new List<byte[]>();
        long gone = 0;
        guest.Failed += () => failed = true;
        guest.PeerLeft += peer => gone = peer;
        host.Received += (_, bytes) => atHost.Add(bytes);
        guest.Received += (_, bytes) => atGuest.Add(bytes);

        async Task<bool> Reach(Func<bool> ready) => await Until(
            () =>
            {
                host.Poll();
                guest.Poll();
                return ready();
            },
            wait,
            10);

        if (!admitted)
        {
            check(await Reach(() => failed) && host.Peers.Count == 0, "porte fermée : le visiteur n'est pas refusé");
        }
        else if (await Reach(() => host.Peers.Count == 1 && guest.Peers.Count == 1))
        {
            long peer = host.Peers.First();
            check(host.PlayerOf(peer) == SteamSocialService.Text(me), "l'hôte ne sait pas qui est entré");
            byte[] big = Enumerable.Range(0, 200_000).Select(i => (byte)(i * 31)).ToArray();
            guest.Send(INetworkTransport.HostPeer, NetCodec.Encode(new KnockMessage(NetMessage.Version, "essai")), reliable: true);
            guest.Send(INetworkTransport.HostPeer, big, reliable: true);
            for (byte i = 0; i < 40; i++)
            {
                host.Send(peer, new[] { i }, reliable: false);
            }

            check(await Reach(() => atHost.Count == 2 && atGuest.Count > 0), "les messages n'arrivent pas");
            check(atHost.Count == 2 && NetCodec.Decode(atHost[0]) is KnockMessage { HeroId: "essai" } && atHost[1].SequenceEqual(big), "les messages arrivent abîmés");
            check(atGuest.Zip(atGuest.Skip(1)).All(p => p.First[0] < p.Second[0]), "un message rapide périmé est passé");
            host.Disconnect(peer);
            check(await Reach(() => gone == INetworkTransport.HostPeer) && host.Peers.Count == 0, "le visiteur raccompagné ne l'apprend pas");
        }
        else
        {
            check(false, "l'appel n'aboutit pas");
        }

        guest.Close();
        host.Close();
    }

    private static async Task<bool> Until(Func<bool> ready, Func<Task> wait, double seconds)
    {
        ulong limit = Godot.Time.GetTicksMsec() + (ulong)(seconds * 1000);
        while (!ready())
        {
            if (Godot.Time.GetTicksMsec() > limit)
            {
                return false;
            }

            await wait();
        }

        return true;
    }
}
