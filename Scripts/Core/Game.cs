using System.Collections.Generic;
using Godot;
using Issekai.Platform;
using Issekai.Simulation.Common;

namespace Issekai.Core;

/// <summary>
/// Point d'entrée unique du jeu (autoload Godot « Game »). Crée, met à jour et arrête
/// les services globaux, et y donne accès.
/// </summary>
/// <remarks>
/// <para>
/// Accès depuis n'importe quel script : <c>Game.Instance.Scenes</c>, <c>Game.Instance.Platform</c>…
/// C'est le SEUL singleton du projet : tous les services passent par lui, ce qui garde
/// les dépendances visibles et l'ordre d'initialisation maîtrisé.
/// </para>
/// <para>
/// Ordre des services : plateforme → scènes → déroulement du jeu. Ils sont mis à jour dans
/// cet ordre et arrêtés dans l'ordre inverse (voir <see cref="IGameService"/>).
/// </para>
/// </remarks>
public partial class Game : Node
{
    private const string LogCategory = "Game";

    private readonly List<IGameService> _services = new();
    private static Game? _instance;

    /// <summary>Instance unique, disponible dès que l'autoload est entré dans l'arbre.</summary>
    public static Game Instance => _instance
        ?? throw new System.InvalidOperationException("Game n'est pas encore chargé (autoload manquant ?).");

    /// <summary>Bus d'événements global (changements d'état, scènes chargées…).</summary>
    public EventBus Events { get; } = new();

    /// <summary>Plateforme de distribution (Steam ou hors ligne).</summary>
    public IPlatformService Platform { get; private set; } = null!;

    /// <summary>Gestionnaire de scènes.</summary>
    public SceneService Scenes { get; private set; } = null!;

    /// <summary>Déroulement global du jeu (états).</summary>
    public GameFlow Flow { get; private set; } = null!;

    public override void _EnterTree()
    {
        if (_instance is not null && _instance != this)
        {
            Log.Error(LogCategory, "Une seconde instance de Game a été créée ; elle est ignorée.");
            QueueFree();
            return;
        }

        _instance = this;
        // Les services doivent continuer à tourner même si le jeu est mis en pause.
        ProcessMode = ProcessModeEnum.Always;
    }

    public override void _Ready()
    {
        Log.Info(LogCategory, $"Démarrage d'Issekai (Godot {Engine.GetVersionInfo()["string"]}).");
        InputActions.RegisterDefaults();

        Platform = AddService(PlatformServiceFactory.Create());
        Scenes = AddService(new SceneService(GetTree(), Events));
        Flow = AddService(new GameFlow(this));

        foreach (IGameService service in _services)
        {
            service.Initialize();
        }

        // Différé : la scène de démarrage doit avoir fini d'entrer dans l'arbre avant qu'on la remplace.
        Callable.From(() => Flow.ChangeState(GameStateId.Boot)).CallDeferred();
    }

    public override void _Process(double delta)
    {
        foreach (IGameService service in _services)
        {
            service.Update(delta);
        }
    }

    public override void _ExitTree()
    {
        if (_instance != this)
        {
            return;
        }

        for (int i = _services.Count - 1; i >= 0; i--)
        {
            _services[i].Shutdown();
        }

        _services.Clear();
        Events.Clear();
        _instance = null;
    }

    /// <summary>Quitte le jeu proprement (les services sont arrêtés dans <see cref="_ExitTree"/>).</summary>
    public void Quit() => GetTree().Quit();

    private T AddService<T>(T service)
        where T : IGameService
    {
        _services.Add(service);
        return service;
    }
}
