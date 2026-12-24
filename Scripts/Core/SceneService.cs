using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Presentation.UI;
using Isekai.Simulation.Common;

namespace Isekai.Core;

/// <summary>
/// Gestionnaire de scènes : charge les scènes en arrière-plan puis les affiche.
/// </summary>
/// <remarks>
/// <para>
/// Le chargement passe par le chargeur multi-thread de Godot
/// (<see cref="ResourceLoader.LoadThreadedRequest"/>) : le jeu ne se fige pas pendant qu'une
/// grosse scène se charge, et <see cref="Progress"/> alimente l'écran de chargement (<see cref="LoadingScreen"/>).
/// </para>
/// <para>
/// Une seule scène est chargée à la fois. Si une nouvelle demande arrive pendant un chargement,
/// elle remplace la précédente : c'est toujours la dernière demande qui s'affiche.
/// </para>
/// </remarks>
public sealed class SceneService : IGameService
{
    private const string LogCategory = "Scenes";

    private readonly SceneTree _tree;
    private readonly EventBus _events;
    // Tableau réutilisé pour lire la progression sans allouer à chaque image.
    private readonly Godot.Collections.Array _progressBuffer = new();

    private readonly LoadingScreen _screen;

    private readonly HashSet<string> _requested = new();
    private bool _hurrying;
    private DisplayServer.VSyncMode _vsync;

    private string? _loadingPath;

    /// <summary>Images à laisser passer avant d'afficher la scène : l'écran de chargement doit être peint avant l'image longue.</summary>
    private int _framesToPaint;

    public SceneService(SceneTree tree, EventBus events, LoadingScreen screen)
    {
        _tree = tree;
        _events = events;
        _screen = screen;
    }

    /// <summary>Indique si un chargement est en cours.</summary>
    public bool IsLoading => _loadingPath is not null;

    /// <summary>Progression du chargement en cours, de 0 à 1.</summary>
    public float Progress { get; private set; }

    /// <summary>Chemin de la dernière scène affichée.</summary>
    public string? CurrentScenePath { get; private set; }

    public void Initialize()
    {
    }

    /// <summary>Lance le chargement de la scène <paramref name="scenePath"/>, puis l'affiche.</summary>
    public void ChangeScene(string scenePath)
    {
        if (!Request(scenePath))
        {
            return;
        }

        _loadingPath = scenePath;
        Progress = 0f;
        _framesToPaint = 0;
        // Le menu et l'histoire arrivent vite ; le monde, lui, prend plusieurs secondes.
        if (scenePath == ScenePaths.World && DisplayServer.GetName() != "headless")
        {
            _framesToPaint = 3;
            _screen.Open();
            Hurry(true);
        }

        Log.Debug(LogCategory, $"Chargement de {scenePath}… (t={Time.GetTicksMsec()} ms)");
        _events.Publish(new SceneLoadStartedEvent(scenePath));
    }

    /// <summary>
    /// Commence à lire une scène sans l'afficher : pendant que le joueur est au menu, le monde se prépare, et
    /// « Continuer » n'a plus qu'à finir.
    /// </summary>
    public void Prepare(string scenePath) => Request(scenePath);

    /// <summary>
    /// Une lecture est-elle encore en cours ? Quitter au milieu arrête .NET sous les pieds du fil de lecture.
    /// Appelé en quittant : on finit donc à pleine vitesse.
    /// </summary>
    public bool FinishReading()
    {
        bool reading = _requested.Any(path => ResourceLoader.LoadThreadedGetStatus(path) == ResourceLoader.ThreadLoadStatus.InProgress);
        Hurry(reading);
        return reading;
    }

    private bool Request(string scenePath)
    {
        if (_requested.Contains(scenePath))
        {
            return true;
        }

        // Pas de sous-fils (useSubThreads) : essayé le 24/12/2026, le chargement du monde ne finit jamais.
        Error error = ResourceLoader.LoadThreadedRequest(scenePath);
        if (error != Error.Ok)
        {
            Log.Error(LogCategory, $"Impossible de lancer le chargement de {scenePath} : {error}.");
            return false;
        }

        _requested.Add(scenePath);
        return true;
    }

    /// <summary>
    /// Chaque texture lue attend l'image suivante pour rejoindre la carte graphique : bridé à 60 images par
    /// seconde, le chargement passe son temps à attendre l'écran. On lève la bride tant que le rideau est là.
    /// </summary>
    private void Hurry(bool hurry)
    {
        if (hurry == _hurrying)
        {
            return;
        }

        _hurrying = hurry;
        if (hurry)
        {
            _vsync = DisplayServer.WindowGetVsyncMode();
            DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        }
        else
        {
            DisplayServer.WindowSetVsyncMode(_vsync);
        }
    }

    public void Update(double delta)
    {
        if (_loadingPath is null)
        {
            return;
        }

        ResourceLoader.ThreadLoadStatus status = ResourceLoader.LoadThreadedGetStatus(_loadingPath, _progressBuffer);
        switch (status)
        {
            case ResourceLoader.ThreadLoadStatus.InProgress:
                if (_progressBuffer.Count > 0)
                {
                    Progress = (float)_progressBuffer[0];
                    _screen.Report(Progress * LoadingScreen.FilesShare);
                }

                break;

            case ResourceLoader.ThreadLoadStatus.Loaded:
                if (--_framesToPaint < 0)
                {
                    ShowLoadedScene(_loadingPath);
                }

                break;

            case ResourceLoader.ThreadLoadStatus.Failed:
            case ResourceLoader.ThreadLoadStatus.InvalidResource:
                Log.Error(LogCategory, $"Échec du chargement de {_loadingPath} ({status}).");
                _requested.Remove(_loadingPath);
                _loadingPath = null;
                Hurry(false);
                _screen.Cancel();
                break;
        }
    }

    public void Shutdown()
    {
    }

    private void ShowLoadedScene(string scenePath)
    {
        _loadingPath = null;
        _requested.Remove(scenePath);
        Hurry(false);
        Progress = 1f;

        if (ResourceLoader.LoadThreadedGet(scenePath) is not PackedScene packed)
        {
            Log.Error(LogCategory, $"{scenePath} n'est pas une scène.");
            _screen.Cancel();
            return;
        }

        Error error = _tree.ChangeSceneToPacked(packed);
        if (error != Error.Ok)
        {
            Log.Error(LogCategory, $"Impossible d'afficher {scenePath} : {error}.");
            _screen.Cancel();
            return;
        }

        CurrentScenePath = scenePath;
        Log.Debug(LogCategory, $"Scène affichée : {scenePath} (t={Time.GetTicksMsec()} ms)");
        _events.Publish(new SceneLoadedEvent(scenePath));
    }
}
