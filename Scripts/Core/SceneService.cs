using Godot;
using Issekai.Simulation.Common;

namespace Issekai.Core;

/// <summary>
/// Gestionnaire de scènes : charge les scènes en arrière-plan puis les affiche.
/// </summary>
/// <remarks>
/// <para>
/// Le chargement passe par le chargeur multi-thread de Godot
/// (<see cref="ResourceLoader.LoadThreadedRequest"/>) : le jeu ne se fige pas pendant qu'une
/// grosse scène se charge, et <see cref="Progress"/> pourra alimenter un écran de chargement.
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

    private string? _loadingPath;

    public SceneService(SceneTree tree, EventBus events)
    {
        _tree = tree;
        _events = events;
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
        Error error = ResourceLoader.LoadThreadedRequest(scenePath);
        if (error != Error.Ok)
        {
            Log.Error(LogCategory, $"Impossible de lancer le chargement de {scenePath} : {error}.");
            return;
        }

        _loadingPath = scenePath;
        Progress = 0f;
        Log.Debug(LogCategory, $"Chargement de {scenePath}…");
        _events.Publish(new SceneLoadStartedEvent(scenePath));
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
                }

                break;

            case ResourceLoader.ThreadLoadStatus.Loaded:
                ShowLoadedScene(_loadingPath);
                break;

            case ResourceLoader.ThreadLoadStatus.Failed:
            case ResourceLoader.ThreadLoadStatus.InvalidResource:
                Log.Error(LogCategory, $"Échec du chargement de {_loadingPath} ({status}).");
                _loadingPath = null;
                break;
        }
    }

    public void Shutdown()
    {
    }

    private void ShowLoadedScene(string scenePath)
    {
        _loadingPath = null;
        Progress = 1f;

        if (ResourceLoader.LoadThreadedGet(scenePath) is not PackedScene packed)
        {
            Log.Error(LogCategory, $"{scenePath} n'est pas une scène.");
            return;
        }

        Error error = _tree.ChangeSceneToPacked(packed);
        if (error != Error.Ok)
        {
            Log.Error(LogCategory, $"Impossible d'afficher {scenePath} : {error}.");
            return;
        }

        CurrentScenePath = scenePath;
        Log.Debug(LogCategory, $"Scène affichée : {scenePath}");
        _events.Publish(new SceneLoadedEvent(scenePath));
    }
}
