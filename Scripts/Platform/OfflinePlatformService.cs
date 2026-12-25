using System;

namespace Isekai.Platform;

/// <summary>
/// Plateforme « hors ligne » : utilisée quand Steam n'est pas disponible (Steam fermé,
/// serveur dédié, tests). Toutes les fonctions répondent sans rien faire.
/// </summary>
public sealed class OfflinePlatformService : IPlatformService
{
    public string PlatformName => "Hors ligne";

    public bool IsOnline => false;

    public ulong PlayerId => 0;

    public string PlayerName { get; } = Environment.UserName;

    /// <summary>Aucun, sauf les amis inventés des essais.</summary>
    public ISocialService? Social { get; } = Array.IndexOf(Godot.OS.GetCmdlineUserArgs(), DemoSocialService.Argument) >= 0 ? new DemoSocialService() : null;

    public void Initialize()
    {
    }

    public void Update(double delta)
    {
    }

    public void Shutdown()
    {
    }
}
