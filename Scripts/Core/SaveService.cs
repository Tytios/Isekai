using System.Linq;
using Godot;
using Isekai.Simulation.Saves;

namespace Isekai.Core;

/// <summary>
/// Sauvegarde de la partie sur le disque (dossier utilisateur de Godot, <c>user://saves/</c>).
/// Accès : <c>Game.Instance.Saves</c>.
/// </summary>
/// <remarks>
/// <para>
/// Le contenu (<see cref="SaveGame"/>) et sa conversion en JSON vivent dans la simulation ; ce
/// service ne fait que lire et écrire le fichier. Une seule partie pour l'instant (emplacement
/// « partie »), les emplacements multiples viendront avec un vrai écran de sauvegarde.
/// </para>
/// <para>
/// Pourquoi une partie « active » : le menu choisit « Continuer » ou « Nouvelle partie », puis la
/// scène d'exploration demande à ce service quoi charger et s'il faut sauvegarder. Un lancement
/// direct de développement (<c>--start=Exploration</c>) ne touche ainsi jamais à la vraie partie,
/// sauf avec <c>--save-slot=nom</c>, qui utilise un emplacement de test.
/// </para>
/// <para>
/// L'écriture passe par un fichier temporaire renommé ensuite : si le jeu s'arrête en pleine
/// écriture, l'ancienne sauvegarde reste intacte.
/// </para>
/// </remarks>
public sealed class SaveService : IGameService
{
    private const string LogCategory = "Saves";
    private const string Folder = "user://saves";
    private const string DefaultSlot = "partie";
    private const string SlotArgumentPrefix = "--save-slot=";

    private string _slot = DefaultSlot;

    /// <summary>Vrai quand la partie en cours doit être sauvegardée (choisie depuis le menu).</summary>
    public bool IsActive { get; private set; }

    /// <summary>Sauvegarde à reprendre au prochain chargement du monde (null : nouvelle partie).</summary>
    public SaveGame? PendingLoad { get; private set; }

    private string SlotPath => $"{Folder}/{_slot}.json";

    public void Initialize()
    {
        // Emplacement de test : sauvegarde active d'office, et reprise si le fichier existe.
        if (OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith(SlotArgumentPrefix, System.StringComparison.Ordinal)) is { } arg)
        {
            _slot = arg[SlotArgumentPrefix.Length..];
            IsActive = true;
            PendingLoad = Read();
            Log.Info(LogCategory, $"Emplacement de test « {_slot} » ({(PendingLoad is null ? "nouvelle partie" : "reprise")}).");
        }
    }

    public void Update(double delta)
    {
    }

    public void Shutdown()
    {
    }

    /// <summary>Une partie sauvegardée existe-t-elle (et est-elle lisible) ?</summary>
    public bool HasSave => Read() is not null;

    /// <summary>Date de la dernière sauvegarde, en heure locale, pour le menu.</summary>
    public System.DateTime? LastSavedLocal => Read()?.SavedAtUtc.ToLocalTime();

    /// <summary>Le menu lance une nouvelle partie : elle remplacera l'ancienne à la première sauvegarde.</summary>
    public void StartNewGame()
    {
        IsActive = true;
        PendingLoad = null;
    }

    /// <summary>Le menu reprend la partie sauvegardée. Faux si elle est absente ou illisible.</summary>
    public bool ContinueGame()
    {
        PendingLoad = Read();
        IsActive = PendingLoad is not null;
        return IsActive;
    }

    /// <summary>
    /// Sauvegarde reprise par le monde : on la consomme, pour qu'un retour au menu suivi d'un
    /// nouveau chargement relise le fichier (plus récent) et pas cette copie.
    /// </summary>
    public SaveGame? TakePendingLoad()
    {
        SaveGame? save = PendingLoad;
        PendingLoad = null;
        return save;
    }

    /// <summary>Écrit la partie (sans effet si aucune partie n'est active).</summary>
    public void Write(SaveGame save)
    {
        if (!IsActive)
        {
            return;
        }

        DirAccess.MakeDirRecursiveAbsolute(Folder);
        string temporary = SlotPath + ".tmp";
        using (FileAccess? file = FileAccess.Open(temporary, FileAccess.ModeFlags.Write))
        {
            if (file is null)
            {
                Log.Error(LogCategory, $"Écriture impossible ({FileAccess.GetOpenError()}) : {temporary}");
                return;
            }

            file.StoreString(SaveCodec.ToJson(save with { SavedAtUtc = System.DateTime.UtcNow }));
        }

        Error error = DirAccess.RenameAbsolute(temporary, SlotPath);
        if (error != Error.Ok)
        {
            Log.Error(LogCategory, $"Échec de la sauvegarde ({error}) : {SlotPath}");
            return;
        }

        Log.Info(LogCategory, "Partie sauvegardée.");
    }

    private SaveGame? Read()
    {
        if (!FileAccess.FileExists(SlotPath))
        {
            return null;
        }

        using FileAccess? file = FileAccess.Open(SlotPath, FileAccess.ModeFlags.Read);
        SaveGame? save = file is null ? null : SaveCodec.FromJson(file.GetAsText());
        if (save is null)
        {
            Log.Error(LogCategory, $"Sauvegarde illisible ou trop récente : {SlotPath}");
        }

        return save;
    }
}
