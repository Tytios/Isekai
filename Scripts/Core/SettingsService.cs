using Godot;

namespace Isekai.Core;

/// <summary>
/// Réglages du joueur (volume, plein écran), gardés dans <c>user://settings.cfg</c> et appliqués
/// au démarrage.
/// </summary>
/// <remarks>
/// Séparés de la sauvegarde de partie : ils appartiennent au poste, pas au personnage. Le fichier
/// n'est écrit que quand le joueur change un réglage ; un fichier absent ou abîmé donne les
/// valeurs par défaut.
/// </remarks>
public sealed class SettingsService : IGameService
{
    private const string LogCategory = "Réglages";
    private const string FilePath = "user://settings.cfg";
    private const string Section = "general";

    /// <summary>Volume général, de 0 (muet) à 1.</summary>
    public float MasterVolume { get; private set; } = 0.8f;

    public bool Fullscreen { get; private set; }

    public void Initialize()
    {
        var file = new ConfigFile();
        if (file.Load(FilePath) == Error.Ok)
        {
            MasterVolume = Mathf.Clamp((float)file.GetValue(Section, "master_volume", MasterVolume), 0f, 1f);
            Fullscreen = (bool)file.GetValue(Section, "fullscreen", Fullscreen);
        }

        ApplyVolume();
        // Le mode fenêtré est celui du projet : on n'y touche que pour passer en plein écran
        // (et jamais sans fenêtre, en lancement de vérification).
        if (Fullscreen && DisplayServer.GetName() != "headless")
        {
            ApplyWindowMode();
        }
    }

    public void SetMasterVolume(float volume)
    {
        MasterVolume = Mathf.Clamp(volume, 0f, 1f);
        ApplyVolume();
        Save();
    }

    public void SetFullscreen(bool fullscreen)
    {
        Fullscreen = fullscreen;
        ApplyWindowMode();
        Save();
    }

    public void Update(double delta)
    {
    }

    public void Shutdown()
    {
    }

    private void ApplyVolume()
        => AudioServer.SetBusVolumeDb(0, MasterVolume <= 0.001f ? -80f : Mathf.LinearToDb(MasterVolume));

    private void ApplyWindowMode()
        => DisplayServer.WindowSetMode(Fullscreen ? DisplayServer.WindowMode.Fullscreen : DisplayServer.WindowMode.Windowed);

    private void Save()
    {
        var file = new ConfigFile();
        file.SetValue(Section, "master_volume", MasterVolume);
        file.SetValue(Section, "fullscreen", Fullscreen);
        if (file.Save(FilePath) != Error.Ok)
        {
            Log.Warning(LogCategory, $"Impossible d'enregistrer {FilePath}.");
        }
    }
}
