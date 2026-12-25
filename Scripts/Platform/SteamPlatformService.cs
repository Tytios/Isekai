using System;
using System.IO;
using System.Runtime.InteropServices;
using Isekai.Core;
using Steamworks;

namespace Isekai.Platform;

/// <summary>
/// Implémentation Steam de <see cref="IPlatformService"/>, basée sur Steamworks.NET.
/// </summary>
/// <remarks>
/// <para>
/// Prérequis pour que Steam démarre :
/// <list type="bullet">
/// <item>le client Steam est lancé et connecté ;</item>
/// <item>en développement, un fichier <c>steam_appid.txt</c> contenant l'AppID (480 = « Spacewar »,
/// l'application de test de Valve) se trouve dans le dossier de travail du jeu ;</item>
/// <item>la DLL native <c>steam_api64.dll</c> est à côté de l'assembly du jeu
/// (copiée automatiquement par le .csproj).</item>
/// </list>
/// </para>
/// <para>
/// Si l'un de ces points manque, <see cref="TryInitialize"/> renvoie faux avec la raison,
/// et <see cref="PlatformServiceFactory"/> bascule sur la plateforme hors ligne :
/// le jeu reste jouable.
/// </para>
/// <para>
/// Steam communique par « callbacks » : <see cref="Update"/> appelle
/// <see cref="SteamAPI.RunCallbacks"/> à chaque image pour les traiter.
/// </para>
/// </remarks>
public sealed class SteamPlatformService : IPlatformService
{
    private const string LogCategory = "Steam";

    private bool _initialized;

    public string PlatformName => "Steam";

    public bool IsOnline => _initialized;

    public ulong PlayerId { get; private set; }

    public string PlayerName { get; private set; } = string.Empty;

    public ISocialService? Social { get; private set; }

    /// <summary>
    /// Tente de se connecter à Steam. Ne lève pas d'exception : renvoie faux et la raison en cas d'échec.
    /// </summary>
    public bool TryInitialize(out string failureReason)
    {
        try
        {
            RegisterNativeLibraryResolver();

            // Vérifie que Steamworks.NET a été compilé pour la bonne architecture (x64)
            // et que la DLL native trouvée est la bonne version.
            if (!Packsize.Test())
            {
                failureReason = "Steamworks.NET n'est pas compilé pour la bonne plateforme (Packsize).";
                return false;
            }

            if (!DllCheck.Test())
            {
                failureReason = "Version de steam_api64.dll incompatible.";
                return false;
            }

            ESteamAPIInitResult result = SteamAPI.InitEx(out string steamMessage);
            if (result != ESteamAPIInitResult.k_ESteamAPIInitResult_OK)
            {
                failureReason = $"{result} : {steamMessage}";
                return false;
            }
        }
        catch (DllNotFoundException exception)
        {
            failureReason = $"steam_api64.dll introuvable ({exception.Message}).";
            return false;
        }
        catch (Exception exception)
        {
            failureReason = $"Erreur inattendue : {exception.Message}";
            return false;
        }

        _initialized = true;
        PlayerId = SteamUser.GetSteamID().m_SteamID;
        PlayerName = SteamFriends.GetPersonaName();
        Social = new SteamSocialService();
        failureReason = string.Empty;
        return true;
    }

    private static bool _resolverRegistered;

    /// <summary>
    /// Indique à .NET où trouver <c>steam_api64.dll</c>.
    /// </summary>
    /// <remarks>
    /// Pourquoi : dans l'éditeur, Godot charge nos assemblies depuis la mémoire (pour le
    /// rechargement à chaud) : leur <c>Assembly.Location</c> est vide et .NET ne cherche alors
    /// les DLL natives qu'à côté de l'exécutable de Godot et dans le PATH. La DLL copiée par le
    /// .csproj était donc ignorée et le jeu basculait toujours en hors ligne.
    /// On cherche explicitement :
    /// <list type="number">
    /// <item>à côté de l'exécutable (jeu exporté) ;</item>
    /// <item>dans <c>Libraries/Steamworks.NET/</c> du projet (éditeur, lancement en développement).</item>
    /// </list>
    /// Un résolveur ne peut être enregistré qu'une fois par assembly, d'où le drapeau.
    /// </remarks>
    private static void RegisterNativeLibraryResolver()
    {
        if (_resolverRegistered)
        {
            return;
        }

        _resolverRegistered = true;
        NativeLibrary.SetDllImportResolver(typeof(SteamAPI).Assembly, (libraryName, _, _) =>
        {
            string fileName = libraryName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)
                ? libraryName
                : libraryName + ".dll";

            string[] candidateDirectories =
            {
                Path.GetDirectoryName(Godot.OS.GetExecutablePath()) ?? string.Empty,
                Godot.ProjectSettings.GlobalizePath("res://Libraries/Steamworks.NET"),
            };

            foreach (string directory in candidateDirectories)
            {
                string candidate = Path.Combine(directory, fileName);
                if (File.Exists(candidate) && NativeLibrary.TryLoad(candidate, out IntPtr handle))
                {
                    return handle;
                }
            }

            // IntPtr.Zero = « je ne sais pas » : .NET poursuit sa recherche habituelle.
            return IntPtr.Zero;
        });
    }

    public void Initialize()
    {
        if (_initialized)
        {
            Log.Info(LogCategory, $"Connecté en tant que {PlayerName} ({PlayerId}).");
        }
    }

    public void Update(double delta)
    {
        if (_initialized)
        {
            SteamAPI.RunCallbacks();
        }
    }

    public void Shutdown()
    {
        if (!_initialized)
        {
            return;
        }

        SteamAPI.Shutdown();
        _initialized = false;
        Log.Info(LogCategory, "Déconnecté.");
    }
}
