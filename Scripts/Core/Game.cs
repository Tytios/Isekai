using System.Collections.Generic;
using Godot;
using Isekai.Platform;
using Isekai.Presentation.UI;
using Isekai.Simulation.Common;

namespace Isekai.Core;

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
/// Ordre des services : plateforme → audio → scènes → déroulement du jeu. Ils sont mis à jour dans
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

    /// <summary>Sons d'interface.</summary>
    public AudioService Audio { get; private set; } = null!;

    /// <summary>Gestionnaire de scènes.</summary>
    public SceneService Scenes { get; private set; } = null!;

    /// <summary>Sauvegarde de la partie.</summary>
    public SaveService Saves { get; private set; } = null!;

    /// <summary>Réglages du joueur (volume, plein écran).</summary>
    public SettingsService Settings { get; private set; } = null!;

    /// <summary>Écran de chargement, au-dessus de toutes les scènes.</summary>
    public LoadingScreen Loading { get; private set; } = null!;

    /// <summary>Déroulement global du jeu (états).</summary>
    public GameFlow Flow { get; private set; } = null!;

    /// <summary>Multijoueur à deux (§12).</summary>
    public NetworkService Net { get; private set; } = null!;

    /// <summary>Manette : elle appuie sur les touches que le jeu connaît.</summary>
    public GamepadService Pad { get; private set; } = null!;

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

    private bool _quitting;

    // Gardées ici : une police relâchée serait relue sans ses pièces.
    private readonly List<FontFile> _fonts = new();

    /// <summary>
    /// Les pièces sont des caractères : chaque police du jeu va les chercher dans coins.ttf quand elle en
    /// rencontre un. Une somme s'affiche ainsi partout de la même façon, sans mise en page.
    /// </summary>
    private void TeachCoinsToFonts()
    {
        var coins = GD.Load<FontFile>("res://Assets/Fonts/coins.ttf");
        foreach (string name in new[] { "PatrickHand-Regular/PatrickHand-Regular", "CaveatBrush-Regular/CaveatBrush-Regular", "MarckScript-Regular/MarckScript-Regular", "Exo2/Exo2-Variable" })
        {
            var font = GD.Load<FontFile>($"res://Assets/Fonts/{name}.ttf");
            font.Fallbacks = new Godot.Collections.Array<Font>(font.Fallbacks) { coins };
            _fonts.Add(font);
        }
    }

    public override void _Ready()
    {
        Log.Info(LogCategory, $"Démarrage de Ponderis (Godot {Engine.GetVersionInfo()["string"]}).");
        // Ici plutôt que dans le projet, dont le nom de code sert aussi au dossier des sauvegardes.
        DisplayServer.WindowSetTitle("Ponderis");
        InputActions.Apply();
        TeachCoinsToFonts();
        GetTree().AutoAcceptQuit = false;

        Platform = AddService(PlatformServiceFactory.Create());
        Audio = AddService(new AudioService(this));
        Settings = AddService(new SettingsService());
        Loading = new LoadingScreen { Name = "Loading" };
        AddChild(Loading);
        Scenes = AddService(new SceneService(GetTree(), Events, Loading));
        Saves = AddService(new SaveService());
        Flow = AddService(new GameFlow(this));
        Net = AddService(new NetworkService(GetTree(), Platform.Social));

        Pad = AddService(new GamepadService(GetWindow()));

        foreach (IGameService service in _services)
        {
            service.Initialize();
        }

        // Différé : la scène de démarrage doit avoir fini d'entrer dans l'arbre avant qu'on la remplace.
        Callable.From(() => Flow.ChangeState(GameStateId.Boot)).CallDeferred();

        ScheduleScreenshotIfRequested();
    }

    /// <summary>
    /// Outil de développement : avec <c>--screenshot=chemin.png</c> (après <c>--</c>), le jeu
    /// enregistre une capture de sa fenêtre au bout de quelques secondes (3 par défaut, ou
    /// <c>--screenshot-delay=8</c>), puis se ferme.
    /// </summary>
    /// <remarks>
    /// Pourquoi : permet de vérifier l'affichage automatiquement (par un script ou un outil)
    /// sans dépendre de ce qui est au premier plan sur l'écran. Le délai laisse le temps à la
    /// scène de se charger de façon asynchrone. Sans effet en mode headless (pas d'image rendue).
    /// </remarks>
    private void ScheduleScreenshotIfRequested()
    {
        const string prefix = "--screenshot=";
        const string delayPrefix = "--screenshot-delay=";
        double delaySeconds = 3.0;

        string? path = null;
        foreach (string argument in OS.GetCmdlineUserArgs())
        {
            if (argument.StartsWith(prefix, System.StringComparison.Ordinal))
            {
                path = argument[prefix.Length..];
            }
            else if (argument.StartsWith(delayPrefix, System.StringComparison.Ordinal)
                && double.TryParse(argument[delayPrefix.Length..], System.Globalization.CultureInfo.InvariantCulture, out double delay))
            {
                delaySeconds = delay;
            }
        }

        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        // En temps réel : le combat accélère le temps du jeu pendant les animations.
        GetTree().CreateTimer(delaySeconds, processAlways: true, processInPhysics: false, ignoreTimeScale: true).Timeout += () =>
        {
            Image image = GetViewport().GetTexture().GetImage();
            if (Settings.HdrOn)
            {
                // En HDR, l'image relue est en lumière « linéaire » : ramenée à ce que l'œil attend, le trop-plein coupé au blanc.
                image.Convert(Image.Format.Rgbaf);
                byte[] raw = image.GetData();
                System.Span<float> values = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, float>(new System.Span<byte>(raw));
                for (int i = 0; i < values.Length; i++)
                {
                    values[i] = i % 4 == 3 ? 1f : new Color(Mathf.Clamp(values[i], 0f, 1f), 0f, 0f).LinearToSrgb().R;
                }

                image = Image.CreateFromData(image.GetWidth(), image.GetHeight(), false, Image.Format.Rgbaf, raw);
                image.Convert(Image.Format.Rgba8);
                Log.Info(LogCategory, $"HDR : possible {DisplayServer.WindowIsHdrOutputSupported()}, actif {DisplayServer.WindowIsHdrOutputEnabled()}, blanc le plus vif {GetWindow().GetOutputMaxLinearValue():0.0}.");
            }

            Error error = image.SavePng(path);
            if (error == Error.Ok)
            {
                Log.Info(LogCategory, $"Capture enregistrée : {path} (t={Time.GetTicksMsec()} ms)");
            }
            else
            {
                Log.Error(LogCategory, $"Échec de la capture ({error}) : {path}");
            }

            Quit();
        };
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
        ReleaseEngineObjects();
    }

    /// <summary>La croix de la fenêtre passe par la même sortie que le menu « Quitter ».</summary>
    public override void _Notification(int what)
    {
        if (what == NotificationWMCloseRequest)
        {
            Quit();
        }
        else if (what == NotificationApplicationFocusOut || what == NotificationCrash)
        {
            // Fenêtre quittée : si Windows s'éteint ou tue le jeu pendant ce temps, rien n'est perdu.
            _instance?.Saves?.SaveNow();
        }
    }

    /// <summary>Quitte le jeu proprement (les services sont arrêtés dans <see cref="_ExitTree"/>).</summary>
    /// <param name="exitCode">Code de sortie du programme (1 : une sonde de test a échoué).</param>
    public void Quit(int exitCode = 0)
    {
        if (_quitting)
        {
            return;
        }

        // Le menu ou le monde se ferme d'abord : on rend ensuite au moteur les maillages, matériaux
        // et tableaux que .NET retenait encore. Rendus après l'arrêt du moteur, ils faisaient
        // planter le jeu à la fermeture (erreur 0xc0000005).
        _quitting = true;
        Saves.SaveNow();
        SceneTree tree = GetTree();
        tree.CurrentScene?.QueueFree();
        if (Scenes.FinishReading() && DisplayServer.GetName() != "headless")
        {
            // Le joueur est déjà parti : la fenêtre aussi, même s'il reste une seconde de lecture à finir.
            GetWindow().Mode = Window.ModeEnum.Minimized;
        }

        QuitWhenRead(tree, exitCode);
    }

    private void QuitWhenRead(SceneTree tree, int exitCode)
    {
        tree.CreateTimer(0.05).Timeout += () =>
        {
            if (Scenes.FinishReading())
            {
                QuitWhenRead(tree, exitCode);
                return;
            }

            ReleaseEngineObjects();
            tree.Quit(exitCode);
        };
    }

    private static void ReleaseEngineObjects()
    {
        System.GC.Collect();
        System.GC.WaitForPendingFinalizers();
    }

    private T AddService<T>(T service)
        where T : IGameService
    {
        _services.Add(service);
        return service;
    }
}
