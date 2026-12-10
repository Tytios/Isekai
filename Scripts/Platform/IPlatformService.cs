using Issekai.Core;

namespace Issekai.Platform;

/// <summary>
/// Accès à la plateforme de distribution (Steam), derrière une interface.
/// </summary>
/// <remarks>
/// Le reste du jeu ne parle jamais directement à Steam : il passe par cette interface.
/// On peut ainsi lancer le jeu sans Steam (tests, serveur dédié, développement hors ligne)
/// avec <see cref="OfflinePlatformService"/>, ou changer de bibliothèque Steam sans toucher au jeu.
/// Les fonctions (succès, lobbies, invitations, réseau) seront ajoutées ici au fur et à mesure.
/// </remarks>
public interface IPlatformService : IGameService
{
    /// <summary>Nom lisible de la plateforme (« Steam », « Hors ligne »).</summary>
    string PlatformName { get; }

    /// <summary>Vrai si la plateforme est connectée et utilisable.</summary>
    bool IsOnline { get; }

    /// <summary>Identifiant unique du joueur sur la plateforme (0 hors ligne).</summary>
    ulong PlayerId { get; }

    /// <summary>Pseudonyme du joueur.</summary>
    string PlayerName { get; }
}
