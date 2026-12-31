using Godot;
using Isekai.Simulation.Common;
using Isekai.Simulation.Controls;
using Isekai.Simulation.World;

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
    private const string KeysSection = "keys";

    /// <summary>Volume général, de 0 (muet) à 1.</summary>
    public float MasterVolume { get; private set; } = 0.8f;

    /// <summary>Volumes séparés (0 à 1) : musique, bruitages, interface.</summary>
    public float MusicVolume { get; private set; } = 0.6f;

    /// <summary>Nature, météo et rumeur des lieux.</summary>
    public float AmbienceVolume { get; private set; } = 0.8f;

    public float EffectsVolume { get; private set; } = 0.9f;

    public float InterfaceVolume { get; private set; } = 0.7f;

    public bool Fullscreen { get; private set; }

    /// <summary>Finesse de l'image. Au premier lancement, d'après la carte graphique.</summary>
    public GraphicsQuality Quality { get; private set; }

    /// <summary>Dernière version de la formation jouée jusqu'au bout sur cet ordinateur (0 : jamais).</summary>
    public int TrainingSeen { get; private set; }

    /// <summary>L'image est réglée, par la mesure ou à la main : le jeu n'y touche plus de lui-même.</summary>
    public bool GraphicsSettled { get; private set; }

    /// <summary>Lissage des bords.</summary>
    public Smoothing Smoothing { get; private set; }

    /// <summary>Définition de l'image calculée.</summary>
    public Upscaling Upscaling { get; private set; }

    /// <summary>Images par seconde au plus ; 0 : autant que l'écran en montre.</summary>
    public int FrameLimit { get; private set; }

    /// <summary>La finesse a changé : le lieu affiché se règle aussi.</summary>
    public event System.Action? QualityChanged;

    /// <summary>Intensité des tremblements de caméra (0 = aucun, confort ; 1 = normal).</summary>
    public float ScreenShake { get; private set; } = 1f;

    /// <summary>Taille des textes et de l'interface, en pour cent.</summary>
    public int TextSize { get; private set; } = 100;

    /// <summary>Couleurs renforcées pour les daltoniens.</summary>
    public ColorAid Colors { get; private set; }

    /// <summary>Combat rapide : animations accélérées (touche V en combat).</summary>
    public bool FastCombat { get; private set; }

    /// <summary>Ralenti et gros plan sur le coup qui termine un combat.</summary>
    public bool Finishers { get; private set; } = true;

    /// <summary>Accessibilité (§7.11) : parade réussie automatique, jamais parfaite.</summary>
    public bool AutoReactions { get; private set; }

    /// <summary>Le héros se déplace aussi avec les touches (sinon : à la souris seulement).</summary>
    public bool KeyboardMovement { get; private set; } = true;

    /// <summary>Cadre du héros déplié (replié par défaut).</summary>
    public bool HeroPanelOpen { get; private set; }

    /// <summary>Boussole en haut de l'écran.</summary>
    public bool Compass { get; private set; } = true;

    /// <summary>Tenir le journal de partie, sur cet ordinateur (temps, combats, cartes).</summary>
    public bool Journal { get; private set; } = true;

    /// <summary>Herbe et petit décor du sol.</summary>
    public Foliage Foliage { get; private set; }

    /// <summary>Écume, scintillement et ronds dans l'eau.</summary>
    public bool RichWater { get; private set; }

    /// <summary>En combat : éclats selon ce qu'on touche, et lueur des coups.</summary>
    public bool CombatSparks { get; private set; } = true;

    /// <summary>L'herbe, l'eau ou les éclats ont changé.</summary>
    public event System.Action? DetailChanged;

    /// <summary>La lumière rebondit sur le décor (gourmand).</summary>
    public bool GlobalLight { get; private set; }

    /// <summary>
    /// Sortie HDR : les torches, la magie et le soleil dépassent le blanc de l'écran. Il faut un écran HDR, et que Windows
    /// l'ait activé ; sinon, le moteur revient seul à l'image ordinaire.
    /// </summary>
    public bool Hdr { get; private set; }

    /// <summary>
    /// Sous Windows, Godot ne sort du HDR qu'avec Direct3D 12, et le pilote se choisit avant la première image. Le jeu tourne
    /// sous Vulkan (un peu plus rapide ici) ; allumer le HDR écrit le choix dans <see cref="DriverFile"/>, lu au lancement
    /// suivant (« project_settings_override » du projet).
    /// </summary>
    public static bool HdrReady { get; } = !System.OperatingSystem.IsWindows() || RenderingServer.GetCurrentRenderingDriverName() == "d3d12";

    private const string DriverFile = "user://pilote.cfg";

    /// <summary>Le HDR est demandé, et ce lancement sait le faire.</summary>
    public bool HdrOn => Hdr && HdrReady;

    /// <summary>L'arrière-plan devient flou en dialogue et en gros plan.</summary>
    public bool SoftBackdrop { get; private set; } = true;

    /// <summary>Langue des textes. Au premier lancement, d'après l'ordinateur.</summary>
    public GameLanguage Language { get; private set; }

    /// <summary>Luminosité du monde (gamma) : 1 = telle quelle ; plus haut, les ombres s'éclaircissent.</summary>
    public float Brightness { get; private set; } = 1f;

    public const float MinBrightness = 0.7f;

    public const float MaxBrightness = 1.6f;

    /// <summary>La luminosité a changé : l'image du monde suit aussitôt, même en pause.</summary>
    public event System.Action? BrightnessChanged;

    /// <summary>Difficulté du monde. À plusieurs, c'est celle de l'hôte.</summary>
    public Difficulty Difficulty { get; private set; } = Difficulty.Normal;

    public void SetDifficulty(Difficulty difficulty)
    {
        Difficulty = difficulty;
        Save();
    }

    public void Initialize()
    {
        Quality = GraphicsProfile.Suggested;
        Smoothing = GraphicsProfile.SmoothingOf(Quality);
        (Foliage, RichWater) = (GraphicsProfile.FoliageOf(Quality), Quality != GraphicsQuality.Light);
        Language = GameTranslation.Suggested;
        var file = new ConfigFile();
        if (file.Load(FilePath) == Error.Ok)
        {
            // Un fichier d'avant la mesure : le joueur vit déjà avec ces réglages, on les lui laisse.
            TrainingSeen = IsTrial ? 0 : (int)file.GetValue(Section, "training_seen", 0);
            GraphicsSettled = (bool)file.GetValue(Section, "graphics_settled", file.HasSectionKey(Section, "quality"));
            Quality = (GraphicsQuality)Mathf.Clamp((int)file.GetValue(Section, "quality", (int)Quality), 0, 2);
            Smoothing = (Smoothing)Mathf.Clamp((int)file.GetValue(Section, "smoothing", (int)GraphicsProfile.SmoothingOf(Quality)), 0, (int)Smoothing.Taa);
            Upscaling = (Upscaling)Mathf.Clamp((int)file.GetValue(Section, "upscaling", (int)Upscaling.Native), 0, (int)Upscaling.Super);
            FrameLimit = Mathf.Clamp((int)file.GetValue(Section, "frame_limit", 0), 0, 240);
            MasterVolume = Mathf.Clamp((float)file.GetValue(Section, "master_volume", MasterVolume), 0f, 1f);
            MusicVolume = Mathf.Clamp((float)file.GetValue(Section, "music_volume", MusicVolume), 0f, 1f);
            AmbienceVolume = Mathf.Clamp((float)file.GetValue(Section, "ambience_volume", AmbienceVolume), 0f, 1f);
            EffectsVolume = Mathf.Clamp((float)file.GetValue(Section, "effects_volume", EffectsVolume), 0f, 1f);
            InterfaceVolume = Mathf.Clamp((float)file.GetValue(Section, "interface_volume", InterfaceVolume), 0f, 1f);
            Fullscreen = (bool)file.GetValue(Section, "fullscreen", Fullscreen);
            ScreenShake = Mathf.Clamp((float)file.GetValue(Section, "screen_shake", ScreenShake), 0f, 1f);
            TextSize = Mathf.Clamp((int)file.GetValue(Section, "text_size", TextSize), Readability.TextSizes[0], Readability.TextSizes[^1]);
            Colors = (ColorAid)Mathf.Clamp((int)file.GetValue(Section, "color_aid", 0), 0, (int)ColorAid.Blue);
            FastCombat = (bool)file.GetValue(Section, "fast_combat", FastCombat);
            Finishers = (bool)file.GetValue(Section, "finishers", Finishers);
            AutoReactions = (bool)file.GetValue(Section, "auto_reactions", AutoReactions);
            Difficulty = (Difficulty)Mathf.Clamp((int)file.GetValue(Section, "difficulty", (int)Difficulty), 0, 2);
            HeroPanelOpen = (bool)file.GetValue(Section, "hero_panel_open", HeroPanelOpen);
            Compass = (bool)file.GetValue(Section, "compass", Compass);
            Journal = (bool)file.GetValue(Section, "journal", Journal);
            Foliage = (Foliage)Mathf.Clamp((int)file.GetValue(Section, "foliage", (int)GraphicsProfile.FoliageOf(Quality)), 0, (int)Foliage.Full);
            RichWater = (bool)file.GetValue(Section, "rich_water", Quality != GraphicsQuality.Light);
            CombatSparks = (bool)file.GetValue(Section, "combat_sparks", CombatSparks);
            GlobalLight = (bool)file.GetValue(Section, "global_light", GlobalLight);
            Hdr = (bool)file.GetValue(Section, "hdr", Hdr);
            SoftBackdrop = (bool)file.GetValue(Section, "soft_backdrop", SoftBackdrop);
            Language = (GameLanguage)Mathf.Clamp((int)file.GetValue(Section, "language", (int)Language), 0, (int)GameLanguage.English);
            Brightness = Mathf.Clamp((float)file.GetValue(Section, "brightness", Brightness), MinBrightness, MaxBrightness);
            KeyboardMovement = (bool)file.GetValue(Section, "keyboard_movement", KeyboardMovement);
            InputActions.Layout = (KeyboardLayout)Mathf.Clamp((int)file.GetValue(Section, "keyboard_layout", 0), 0, 2);
            foreach ((string action, _, _) in InputActions.Rebindable)
            {
                InputActions.Bindings.Load(action, (long)file.GetValue(KeysSection, action, 0L));
            }

            InputActions.Apply();
        }

        ForceQualityForCaptures();
        GameTranslation.Apply(Language);
        ApplyGraphics();
        Readability.ApplyTextSize(Game.Instance.GetWindow(), TextSize);
        Readability.ApplyColors(Game.Instance, Colors, HdrOn);
        Engine.MaxFps = FrameLimit;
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

    public void SetMusicVolume(float volume)
    {
        MusicVolume = Mathf.Clamp(volume, 0f, 1f);
        ApplyVolume();
        Save();
    }

    public void SetAmbienceVolume(float volume)
    {
        AmbienceVolume = Mathf.Clamp(volume, 0f, 1f);
        ApplyVolume();
        Save();
    }

    public void SetEffectsVolume(float volume)
    {
        EffectsVolume = Mathf.Clamp(volume, 0f, 1f);
        ApplyVolume();
        Save();
    }

    public void SetInterfaceVolume(float volume)
    {
        InterfaceVolume = Mathf.Clamp(volume, 0f, 1f);
        ApplyVolume();
        Save();
    }

    /// <summary>Le plein écran a changé : l'interrupteur des options suit.</summary>
    public event System.Action<bool>? FullscreenChanged;

    public void SetFullscreen(bool fullscreen)
    {
        Fullscreen = fullscreen;
        ApplyWindowMode();
        FullscreenChanged?.Invoke(fullscreen);
        Save();
    }

    public void SetQuality(GraphicsQuality quality)
    {
        GraphicsSettled = true;
        // Seulement la finesse : la définition et l'anticrénelage restent ceux que le joueur a choisis.
        Quality = quality;
        ApplyGraphics();
        QualityChanged?.Invoke();
        Save();
    }

    /// <summary>Applique une finesse, avec le lissage qui va avec, sans l'enregistrer (mesures).</summary>
    public void TryQuality(GraphicsQuality quality)
    {
        Quality = quality;
        Smoothing = GraphicsProfile.SmoothingOf(quality);
        ApplyGraphics();
        QualityChanged?.Invoke();
    }

    /// <summary>Applique un cran de l'échelle mesurée, sans l'enregistrer.</summary>
    public void TryRung(GraphicsRung rung)
    {
        Quality = rung switch { GraphicsRung.Splendid or GraphicsRung.Fine => GraphicsQuality.Fine, GraphicsRung.Balanced => GraphicsQuality.Balanced, _ => GraphicsQuality.Light };
        Smoothing = GraphicsProfile.SmoothingOf(Quality);
        Upscaling = rung switch { GraphicsRung.LightSmaller => Upscaling.Fsr2Quality, GraphicsRung.LightSmallest => Upscaling.Fsr2Performance, _ => Upscaling.Native };
        (Foliage, RichWater, GlobalLight) = (GraphicsProfile.FoliageOf(Quality), Quality != GraphicsQuality.Light, rung == GraphicsRung.Splendid);
        ApplyGraphics();
        QualityChanged?.Invoke();
        DetailChanged?.Invoke();
    }

    /// <summary>La formation est finie : on peut désormais la passer, jusqu'à ce qu'elle change.</summary>
    public void NoteTraining(int version)
    {
        if (TrainingSeen < version)
        {
            TrainingSeen = version;
            Save();
        }
    }

    /// <summary>Garde les réglages en place : la mesure est faite.</summary>
    public void KeepGraphics()
    {
        GraphicsSettled = true;
        Save();
    }

    /// <summary>Remesure au prochain départ.</summary>
    public void ForgetGraphics()
    {
        GraphicsSettled = false;
        Save();
    }

    /// <summary>Essaie une définition et un lissage sans les enregistrer (mesures).</summary>
    public void TryRender(Upscaling upscaling, Smoothing smoothing)
    {
        (Upscaling, Smoothing) = (upscaling, smoothing);
        ApplyGraphics();
    }

    public void SetSmoothing(Smoothing smoothing)
    {
        GraphicsSettled = true;
        Smoothing = smoothing;
        ApplyGraphics();
        Save();
    }

    public void SetUpscaling(Upscaling upscaling)
    {
        GraphicsSettled = true;
        Upscaling = upscaling;
        ApplyGraphics();
        Save();
    }

    private void ApplyGraphics()
    {
        Window window = Game.Instance.GetWindow();
        GraphicsProfile.Apply(window, Quality, Smoothing, Upscaling);
        if (window.HdrOutputRequested != HdrOn)
        {
            window.HdrOutputRequested = HdrOn;
        }
    }

    public void SetHdr(bool on)
    {
        Hdr = on;
        if (System.OperatingSystem.IsWindows())
        {
            var driver = new ConfigFile();
            driver.SetValue("rendering", "rendering_device/driver.windows", on ? "d3d12" : "vulkan");
            driver.Save(DriverFile);
        }

        ApplyGraphics();
        Readability.ApplyColors(Game.Instance, Colors, HdrOn);
        QualityChanged?.Invoke();
        Save();
    }

    public void SetFrameLimit(int limit)
    {
        FrameLimit = limit;
        Engine.MaxFps = limit;
        Save();
    }

    /// <summary>Développement : « --quality=light », « --smoothing=taa », « --upscaling=fsr2quality », « --text=120 », « --colors=green », sans rien enregistrer.</summary>
    private void ForceQualityForCaptures()
    {
        Hdr |= System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--hdr") >= 0;
        if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--global-light") >= 0)
        {
            GlobalLight = true;
        }
        else if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--no-global-light") >= 0)
        {
            GlobalLight = false;
        }

        if (Forced<GraphicsQuality>("--quality=") is { } quality)
        {
            Quality = quality;
            Smoothing = GraphicsProfile.SmoothingOf(quality);
            (Foliage, RichWater) = (GraphicsProfile.FoliageOf(quality), quality != GraphicsQuality.Light);
        }

        Foliage = Forced<Foliage>("--foliage=") ?? Foliage;

        Smoothing = Forced<Smoothing>("--smoothing=") ?? Smoothing;
        Upscaling = Forced<Upscaling>("--upscaling=") ?? Upscaling;
        foreach (string argument in OS.GetCmdlineUserArgs())
        {
            Brightness = argument.StartsWith("--brightness=", System.StringComparison.Ordinal) ? Mathf.Clamp(argument["--brightness=".Length..].ToFloat(), MinBrightness, MaxBrightness) : Brightness;
            TextSize = argument.StartsWith("--text=", System.StringComparison.Ordinal) ? argument["--text=".Length..].ToInt() : TextSize;
        }

        Colors = Forced<ColorAid>("--colors=") ?? Colors;
        Language = Forced<GameLanguage>("--language=") ?? Language;
    }

    private static T? Forced<T>(string prefix)
        where T : struct, System.Enum
    {
        foreach (string argument in OS.GetCmdlineUserArgs())
        {
            if (argument.StartsWith(prefix, System.StringComparison.Ordinal) && System.Enum.TryParse(argument[prefix.Length..], ignoreCase: true, out T forced))
            {
                return forced;
            }
        }

        return null;
    }

    public void SetScreenShake(float scale)
    {
        ScreenShake = Mathf.Clamp(scale, 0f, 1f);
        Save();
    }

    public void SetTextSize(int percent)
    {
        TextSize = percent;
        Readability.ApplyTextSize(Game.Instance.GetWindow(), percent);
        Save();
    }

    public void SetColors(ColorAid aid)
    {
        Colors = aid;
        Readability.ApplyColors(Game.Instance, aid, HdrOn);
        Save();
    }

    public void SetFastCombat(bool fast)
    {
        FastCombat = fast;
        Save();
    }

    public void SetFinishers(bool on)
    {
        Finishers = on;
        Save();
    }

    public void SetAutoReactions(bool auto)
    {
        AutoReactions = auto;
        Save();
    }

    public void SetHeroPanelOpen(bool open)
    {
        HeroPanelOpen = open;
        Save();
    }

    public void SetGlobalLight(bool on)
    {
        GraphicsSettled = true;
        TryGlobalLight(on);
        Save();
    }

    /// <summary>Essaie sans enregistrer (mesures, captures).</summary>
    public void TryGlobalLight(bool on)
    {
        GlobalLight = on;
        QualityChanged?.Invoke();
    }

    public void SetFoliage(Foliage foliage)
    {
        GraphicsSettled = true;
        TryFoliage(foliage);
        Save();
    }

    /// <summary>Essaie sans enregistrer (mesures, captures).</summary>
    public void TryFoliage(Foliage foliage)
    {
        Foliage = foliage;
        DetailChanged?.Invoke();
    }

    public void SetRichWater(bool on)
    {
        GraphicsSettled = true;
        TryRichWater(on);
        Save();
    }

    public void TryRichWater(bool on)
    {
        RichWater = on;
        DetailChanged?.Invoke();
    }

    public void SetCombatSparks(bool on)
    {
        CombatSparks = on;
        DetailChanged?.Invoke();
        Save();
    }

    public void SetSoftBackdrop(bool on)
    {
        SoftBackdrop = on;
        Save();
    }

    public void SetLanguage(GameLanguage language)
    {
        Language = language;
        GameTranslation.Apply(language);
        Save();
    }

    public void SetBrightness(float brightness)
    {
        Brightness = Mathf.Clamp(brightness, MinBrightness, MaxBrightness);
        BrightnessChanged?.Invoke();
        Save();
    }

    public void SetJournal(bool on)
    {
        Journal = on;
        Save();
    }

    public void SetCompass(bool on)
    {
        Compass = on;
        Save();
    }

    public void SetKeyboardMovement(bool on)
    {
        KeyboardMovement = on;
        Save();
    }

    public void SetKeyboardLayout(KeyboardLayout layout)
    {
        InputActions.Layout = layout;
        InputActions.Apply();
        Save();
    }

    /// <summary>Change la touche d'une commande (position physique).</summary>
    public RebindResult Rebind(string action, Key physicalKey)
    {
        RebindResult result = InputActions.Bindings.Rebind(action, (long)physicalKey);
        if (result != RebindResult.Reserved)
        {
            InputActions.Apply();
            Save();
        }

        return result;
    }

    public void ResetKeys()
    {
        InputActions.Bindings.Reset();
        InputActions.Apply();
        Save();
    }

    public void Update(double delta)
    {
    }

    public void Shutdown() => GameTranslation.Release();

    private void ApplyVolume()
    {
        AudioService.SetVolume("Master", MasterVolume);
        AudioService.SetVolume(AudioService.MusicBus, MusicVolume);
        AudioService.SetVolume(AudioService.EffectsBus, EffectsVolume);
        AudioService.SetVolume(AudioService.AmbienceBus, AmbienceVolume);
        AudioService.SetVolume(AudioService.InterfaceBus, InterfaceVolume);
    }

    /// <summary>
    /// Faux si le jeu est affiché dans l'onglet « Jeu » de l'éditeur : sa fenêtre appartient alors à
    /// l'éditeur, et Windows ne peut pas l'agrandir à tout l'écran.
    /// </summary>
    public static bool CanGoFullscreen => !Engine.IsEmbeddedInEditor();

    private void ApplyWindowMode()
    {
        if (CanGoFullscreen)
        {
            DisplayServer.WindowSetMode(Fullscreen ? DisplayServer.WindowMode.Fullscreen : DisplayServer.WindowMode.Windowed);
        }
    }

    /// <summary>Un essai (réglage imposé, capture, contrôle) ne doit jamais rester dans les réglages du joueur.</summary>
    private static readonly string[] Trials = { "--probe=", "--screenshot=", "--show=", "--detect", "--tutorial", "--save-slot=", "--quality=", "--foliage=", "--smoothing=", "--upscaling=", "--global-light", "--no-global-light", "--brightness=", "--text=", "--colors=", "--language=" };

    private static bool IsTrial => System.Array.Exists(OS.GetCmdlineUserArgs(), a => System.Array.Exists(Trials, t => a.StartsWith(t, System.StringComparison.Ordinal)));

    private void Save()
    {
        if (IsTrial)
        {
            return;
        }

        var file = new ConfigFile();
        file.SetValue(Section, "master_volume", MasterVolume);
        file.SetValue(Section, "music_volume", MusicVolume);
        file.SetValue(Section, "effects_volume", EffectsVolume);
        file.SetValue(Section, "ambience_volume", AmbienceVolume);
        file.SetValue(Section, "interface_volume", InterfaceVolume);
        file.SetValue(Section, "fullscreen", Fullscreen);
        file.SetValue(Section, "training_seen", TrainingSeen);
        file.SetValue(Section, "graphics_settled", GraphicsSettled);
        file.SetValue(Section, "quality", (int)Quality);
        file.SetValue(Section, "smoothing", (int)Smoothing);
        file.SetValue(Section, "upscaling", (int)Upscaling);
        file.SetValue(Section, "frame_limit", FrameLimit);
        file.SetValue(Section, "screen_shake", ScreenShake);
        file.SetValue(Section, "text_size", TextSize);
        file.SetValue(Section, "color_aid", (int)Colors);
        file.SetValue(Section, "fast_combat", FastCombat);
        file.SetValue(Section, "finishers", Finishers);
        file.SetValue(Section, "auto_reactions", AutoReactions);
        file.SetValue(Section, "hero_panel_open", HeroPanelOpen);
        file.SetValue(Section, "compass", Compass);
        file.SetValue(Section, "journal", Journal);
        file.SetValue(Section, "foliage", (int)Foliage);
        file.SetValue(Section, "rich_water", RichWater);
        file.SetValue(Section, "combat_sparks", CombatSparks);
        file.SetValue(Section, "global_light", GlobalLight);
        file.SetValue(Section, "hdr", Hdr);
        file.SetValue(Section, "soft_backdrop", SoftBackdrop);
        file.SetValue(Section, "language", (int)Language);
        file.SetValue(Section, "brightness", Brightness);
        file.SetValue(Section, "keyboard_movement", KeyboardMovement);
        file.SetValue(Section, "difficulty", (int)Difficulty);
        file.SetValue(Section, "keyboard_layout", (int)InputActions.Layout);
        foreach ((string action, _, _) in InputActions.Rebindable)
        {
            // Seules les touches changées sont écrites : les autres suivront une évolution du jeu.
            if (!InputActions.Bindings.IsDefault(action))
            {
                file.SetValue(KeysSection, action, InputActions.Bindings[action]);
            }
        }

        if (file.Save(FilePath) != Error.Ok)
        {
            Log.Warning(LogCategory, $"Impossible d'enregistrer {FilePath}.");
        }
    }
}
