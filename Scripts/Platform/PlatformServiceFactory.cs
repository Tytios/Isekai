using Godot;
using Isekai.Core;

namespace Isekai.Platform;

/// <summary>
/// Choisit la plateforme au démarrage : Steam si possible, sinon le mode hors ligne.
/// </summary>
public static class PlatformServiceFactory
{
    private const string LogCategory = "Platform";

    /// <summary>
    /// Argument de ligne de commande pour forcer le mode hors ligne
    /// (serveur dédié, tests, ou développement sans Steam) : <c>--offline</c>.
    /// </summary>
    public const string OfflineArgument = "--offline";

    public static IPlatformService Create()
    {
        if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), OfflineArgument) >= 0
            || System.Array.IndexOf(OS.GetCmdlineUserArgs(), DemoSocialService.Argument) >= 0
            || System.Array.IndexOf(OS.GetCmdlineArgs(), OfflineArgument) >= 0)
        {
            Log.Info(LogCategory, "Mode hors ligne demandé.");
            return new OfflinePlatformService();
        }

        var steam = new SteamPlatformService();
        if (steam.TryInitialize(out string reason))
        {
            return steam;
        }

        Log.Warning(LogCategory, $"Steam indisponible, passage en mode hors ligne. Raison : {reason}");
        return new OfflinePlatformService();
    }
}
