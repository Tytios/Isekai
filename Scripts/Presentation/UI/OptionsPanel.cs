using System;
using System.Collections.Generic;
using Godot;
using Isekai.Core;
using Isekai.Simulation.Controls;
using Isekai.Simulation.World;

namespace Isekai.Presentation.UI;

/// <summary>Onglets des options, dans l'ordre où ils se présentent.</summary>
public enum OptionsPage
{
    General,
    Display,
    Sound,
    Comfort,
    Keys,
}

/// <summary>
/// Les options, partagées par le menu principal et le menu de pause : un onglet par sujet, dans une
/// fenêtre qui garde sa taille. LB et RB (ou Page haut et Page bas) passent d'un onglet à l'autre.
/// </summary>
public partial class OptionsPanel : VBoxContainer
{
    private readonly Dictionary<string, Button> _keyButtons = new();

    /// <summary>Hauteur d'un onglet : la fenêtre tient à l'écran même avec les plus grands textes.</summary>
    private const float PageHeight = 372f;

    private readonly Dictionary<OptionsPage, (Button Tab, Control Page)> _pages = new();
    private OptionsPage _shown;
    private Button _layout = null!;
    private CheckButton _fast = null!;
    private Label _message = null!;
    private string? _capturing;

    /// <summary>Le joueur quitte les options.</summary>
    public event Action? Closed;

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(720, 0);
        AddThemeConstantOverride("separation", 8);
        AddChild(new MenuBanner("banner_options", "OPTIONS", 76f, 0.5f));
        var tabs = new HBoxContainer();
        tabs.AddThemeConstantOverride("separation", 6);
        AddChild(tabs);
        var frame = new MarginContainer { CustomMinimumSize = new Vector2(0, PageHeight) };
        AddChild(frame);
        AddPage(OptionsPage.General, "JEU", BuildGeneral());
        AddPage(OptionsPage.Display, "IMAGE", BuildDisplay());
        AddPage(OptionsPage.Sound, "SON", BuildSound());
        AddPage(OptionsPage.Comfort, "LECTURE", BuildComfort());
        AddPage(OptionsPage.Keys, "COMMANDES", BuildKeys());
        AddButton(this, "RETOUR", Back);
        ShowPage(OptionsPage.General);
        InputActions.Changed += RefreshKeys;
        RefreshKeys();

        void AddPage(OptionsPage page, string name, Control content)
        {
            Button tab = AddButton(tabs, name, () =>
            {
                Game.Instance.Audio.PlayUi(UiSound.Click);
                ShowPage(page);
            });
            tab.ToggleMode = true;
            tab.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            _pages[page] = (tab, content);
            frame.AddChild(content);
        }
    }

    public override void _ExitTree() => InputActions.Changed -= RefreshKeys;

    public void ShowPage(OptionsPage page)
    {
        _shown = page;
        foreach ((OptionsPage other, (Button tab, Control content)) in _pages)
        {
            tab.SetPressedNoSignal(other == page);
            content.Visible = other == page;
        }

        StopCapture();
    }

    /// <summary>Hors des options (Échap, RETOUR).</summary>
    public void Back()
    {
        Game.Instance.Audio.PlayUi(UiSound.Cancel);
        StopCapture();
        Closed?.Invoke();
    }

    /// <summary>D'un onglet à l'autre sans la souris ; le choix se place sur le nouvel onglet.</summary>
    public override void _UnhandledInput(InputEvent inputEvent)
    {
        int step = inputEvent switch
        {
            InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.LeftShoulder } or InputEventKey { Pressed: true, Keycode: Key.Pageup } => -1,
            InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.RightShoulder } or InputEventKey { Pressed: true, Keycode: Key.Pagedown } => 1,
            _ => 0,
        };
        if (step == 0 || !IsVisibleInTree())
        {
            return;
        }

        Game.Instance.Audio.PlayUi(UiSound.Click);
        ShowPage((OptionsPage)Mathf.PosMod((int)_shown + step, _pages.Count));
        _pages[_shown].Tab.GrabFocus();
        GetViewport().SetInputAsHandled();
    }

    /// <summary>En attente d'une touche : on la prend avant tout le monde, même si elle sert ailleurs.</summary>
    public override void _Input(InputEvent inputEvent)
    {
        if (_capturing is not { } action || !IsVisibleInTree() || inputEvent is not InputEventKey { Pressed: true, Echo: false } key)
        {
            return;
        }

        GetViewport().SetInputAsHandled();
        if (key.PhysicalKeycode == Key.Escape)
        {
            StopCapture();
            return;
        }

        RebindResult result = Game.Instance.Settings.Rebind(action, key.PhysicalKeycode);
        StopCapture();
        Game.Instance.Audio.PlayUi(result == RebindResult.Reserved ? UiSound.Error : UiSound.Confirm);
        _message.Text = result switch
        {
            RebindResult.Reserved => $"{InputActions.KeyName(key.PhysicalKeycode)} est réservée par le jeu : choisis une autre touche.",
            RebindResult.Swapped => "Cette touche servait déjà : les deux commandes ont échangé leurs touches.",
            _ => string.Empty,
        };
    }

    private VBoxContainer BuildGeneral()
    {
        VBoxContainer box = Page();
        SettingsService settings = Game.Instance.Settings;
        Button language = null!;
        language = AddButton(box, LanguageText(settings.Language), () =>
        {
            Game.Instance.Audio.PlayUi(UiSound.Click);
            settings.SetLanguage(settings.Language == GameLanguage.French ? GameLanguage.English : GameLanguage.French);
            language.Text = LanguageText(settings.Language);
        });
        // Écrit dans les deux langues : c'est celui qui ne lit pas l'autre qui le cherche.
        language.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        box.AddChild(new SectionTitle("COMBAT"));
        Button difficulty = null!;
        HBoxContainer fight = Pair(box);
        difficulty = AddButton(fight, DifficultyText(settings.Difficulty), () =>
        {
            Game.Instance.Audio.PlayUi(UiSound.Click);
            settings.SetDifficulty((Difficulty)(((int)settings.Difficulty + 1) % 3));
            difficulty.Text = DifficultyText(settings.Difficulty);
        });
        difficulty.TooltipText = "Force des monstres et des gardiens de ruines. Se change à tout moment.";
        _fast = AddSwitch(fight, "COMBAT RAPIDE", settings.FastCombat, settings.SetFastCombat);
        HBoxContainer parry = Pair(box);
        AddSwitch(parry, "PARADE AUTOMATIQUE", settings.AutoReactions, settings.SetAutoReactions)
            .TooltipText = "Le héros pare tout seul, mais jamais parfaitement.";
        AddSwitch(parry, "RALENTI AU COUP FATAL", settings.Finishers, settings.SetFinishers);
        box.AddChild(new SectionTitle("JOURNAL DE PARTIE"));
        AddSwitch(box, "NOTER MA PARTIE", settings.Journal, settings.SetJournal)
            .TooltipText = "Le jeu note le temps de chaque étape, tes combats et tes cartes, dans un fichier de cet ordinateur. Rien n'est envoyé.";
        AddButton(box, "OUVRIR", () =>
        {
            Game.Instance.Audio.PlayUi(UiSound.Click);
            string folder = World.WorldController.JournalFolder;
            System.IO.Directory.CreateDirectory(folder);
            OS.ShellOpen(folder);
        }).TooltipText = "Le dossier où le journal est rangé.";
        return box;
    }

    private VBoxContainer BuildSound()
    {
        VBoxContainer box = Page();
        SettingsService settings = Game.Instance.Settings;
        AddVolume(box, "GÉNÉRAL", settings.MasterVolume, settings.SetMasterVolume, () => Game.Instance.Audio.PlayUi(UiSound.Select));
        AddVolume(box, "MUSIQUE", settings.MusicVolume, settings.SetMusicVolume, () => { });
        AddVolume(box, "NATURE ET LIEUX", settings.AmbienceVolume, settings.SetAmbienceVolume, () => { });
        AddVolume(box, "BRUITAGES", settings.EffectsVolume, settings.SetEffectsVolume, () => Game.Instance.Audio.Play(Sfx.Hit));
        AddVolume(box, "INTERFACE", settings.InterfaceVolume, settings.SetInterfaceVolume, () => Game.Instance.Audio.PlayUi(UiSound.Select));
        return box;
    }

    private VBoxContainer BuildDisplay()
    {
        VBoxContainer box = Page();
        SettingsService settings = Game.Instance.Settings;
        CheckButton fullscreen = AddSwitch(box, "PLEIN ÉCRAN", settings.Fullscreen, settings.SetFullscreen);
        void Follow(bool on) => fullscreen.SetPressedNoSignal(on);
        settings.FullscreenChanged += Follow;
        fullscreen.TreeExiting += () => settings.FullscreenChanged -= Follow;
        if (!SettingsService.CanGoFullscreen)
        {
            // Lancé depuis l'éditeur : on dit pourquoi rien ne se passerait, au lieu d'un interrupteur muet.
            fullscreen.Disabled = true;
            box.AddChild(new Label
            {
                ThemeTypeVariation = "MutedLabel",
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                Text = "Le jeu tourne dans l'onglet « Jeu » de l'éditeur Godot. Pour le plein écran : onglet « Jeu », menu ⋮, décocher l'intégration du jeu, puis relancer.",
            });
        }

        AddVolume(box, "LUMINOSITÉ", settings.Brightness, settings.SetBrightness, () => { }, SettingsService.MinBrightness, SettingsService.MaxBrightness)
            .TooltipText = "Éclaircit ou assombrit le monde, pas les textes. 100 % : l'image d'origine.";
        Button quality = null!, smoothing = null!, upscaling = null!;
        void Show()
        {
            quality.Text = QualityText(settings.Quality);
            upscaling.Text = UpscalingText(settings.Upscaling);
            bool rebuilt = GraphicsProfile.IsTemporal(settings.Upscaling);
            smoothing.Text = rebuilt ? "ANTICRÉNELAGE  ·  CELUI DE FSR 2" : SmoothingText(settings.Smoothing);
            smoothing.Disabled = rebuilt;
        }

        quality = AddButton(box, string.Empty, () =>
        {
            Game.Instance.Audio.PlayUi(UiSound.Click);
            settings.SetQuality((GraphicsQuality)(((int)settings.Quality + 2) % 3));
            Show();
        });
        quality.TooltipText = "Ombres, brume et lumière. Ne touche pas à tes autres réglages.";
        upscaling = AddButton(box, string.Empty, () =>
        {
            Game.Instance.Audio.PlayUi(UiSound.Click);
            settings.SetUpscaling((Upscaling)(((int)settings.Upscaling + 1) % 4));
            Show();
        });
        upscaling.TooltipText = "FSR 2 soulage une carte graphique qui peine. Supérieure : la plus belle, et la plus lourde.";
        smoothing = AddButton(box, string.Empty, () =>
        {
            Game.Instance.Audio.PlayUi(UiSound.Click);
            settings.SetSmoothing((Smoothing)(((int)settings.Smoothing + 1) % 5));
            Show();
        });
        smoothing.TooltipText = "Adoucit les bords en escalier. MSAA est le plus net ; FXAA le plus léger ; TAA le plus lisse, mais plus flou.";
        Show();
        HBoxContainer ground = Pair(box);
        Button foliage = null!;
        foliage = AddButton(ground, FoliageText(settings.Foliage), () =>
        {
            Game.Instance.Audio.PlayUi(UiSound.Click);
            settings.SetFoliage((Foliage)(((int)settings.Foliage + 2) % 3));
            foliage.Text = FoliageText(settings.Foliage);
        });
        foliage.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        foliage.TooltipText = "Herbe, fleurs, feuilles et cailloux. La première chose à alléger si le jeu ralentit.";
        CheckButton water = AddSwitch(ground, "EAU VIVANTE", settings.RichWater, settings.SetRichWater);
        water.TooltipText = "Écume, scintillement et ronds dans l'eau.";
        HBoxContainer second = Pair(box);
        CheckButton light = AddSwitch(second, "LUMIÈRE GLOBALE", settings.GlobalLight, settings.SetGlobalLight);
        light.TooltipText = "La lumière rebondit sur le décor. À couper si le jeu ralentit.";
        AddSwitch(second, "FLOU D'ARRIÈRE-PLAN", settings.SoftBackdrop, settings.SetSoftBackdrop)
            .TooltipText = "Quand tu parles à quelqu'un, et sur les grands coups. Éteint en finesse légère.";
        HBoxContainer third = Pair(box);
        string HdrText() => settings.Hdr == settings.HdrOn ? "HDR" : "HDR  ·  AU PROCHAIN LANCEMENT";
        CheckButton hdr = null!;
        hdr = AddSwitch(third, HdrText(), settings.Hdr, on =>
        {
            settings.SetHdr(on);
            hdr.Text = HdrText();
        });
        AddSwitch(third, "ÉCLATS DE COMBAT", settings.CombatSparks, settings.SetCombatSparks)
            .TooltipText = "Étincelles, copeaux et lueurs quand un coup porte.";
        hdr.TooltipText = "Torches, magie et soleil plus lumineux que le blanc. Il faut un écran HDR, activé aussi dans Windows.";
        Button limit = null!;
        HBoxContainer last = Pair(box);
        limit = AddButton(last, LimitText(settings.FrameLimit), () =>
        {
            Game.Instance.Audio.PlayUi(UiSound.Click);
            settings.SetFrameLimit(settings.FrameLimit switch { 0 => 60, 60 => 30, _ => 0 });
            limit.Text = LimitText(settings.FrameLimit);
        });
        limit.TooltipText = "Si le jeu rame : finesse légère, ou FSR 2. Limiter les images par seconde fait moins chauffer un ordinateur portable.";
        limit.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        Button detect = null!;
        detect = AddButton(last, "DÉTECTER", async () =>
        {
            Game.Instance.Audio.PlayUi(UiSound.Click);
            if (Game.Instance.Flow.Current != GameStateId.Exploration || !GraphicsDetector.IsPossible)
            {
                // Au menu, il n'y a pas de monde à mesurer.
                settings.ForgetGraphics();
                detect.Text = "À LA PROCHAINE PARTIE";
                return;
            }

            detect.Disabled = true;
            detect.Text = "MESURE…";
            await GraphicsDetector.Run(GetViewport());
            if (!IsInstanceValid(detect))
            {
                return;
            }

            detect.Disabled = false;
            detect.Text = "C'EST RÉGLÉ";
            foliage.Text = FoliageText(settings.Foliage);
            water.SetPressedNoSignal(settings.RichWater);
            light.SetPressedNoSignal(settings.GlobalLight);
            Show();
        });
        detect.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        detect.TooltipText = "Mesure quelques secondes, puis choisit pour ton ordinateur. À faire dehors, là où il y a le plus à dessiner.";
        return box;
    }

    private VBoxContainer BuildComfort()
    {
        VBoxContainer box = Page();
        SettingsService settings = Game.Instance.Settings;
        Button size = null!, colors = null!;
        string Size() => $"TAILLE DES TEXTES  ·  {(settings.TextSize == 100 ? "NORMALE" : $"{settings.TextSize} %")}";
        size = AddButton(box, Size(), () =>
        {
            Game.Instance.Audio.PlayUi(UiSound.Click);
            int at = System.Array.IndexOf(Readability.TextSizes, settings.TextSize);
            settings.SetTextSize(Readability.TextSizes[(at + 1) % Readability.TextSizes.Length]);
            size.Text = Size();
        });
        size.TooltipText = "Agrandit toute l'interface : textes, cartes et boutons.";
        colors = AddButton(box, ColorsText(settings.Colors), () =>
        {
            Game.Instance.Audio.PlayUi(UiSound.Click);
            settings.SetColors((ColorAid)(((int)settings.Colors + 1) % 4));
            colors.Text = ColorsText(settings.Colors);
        });
        colors.TooltipText = "Pour les daltoniens : décale les teintes que tu confonds vers d'autres que tu distingues.";
        AddSwitch(box, "BOUSSOLE EN HAUT DE L'ÉCRAN", settings.Compass, settings.SetCompass);
        AddSwitch(box, "TREMBLEMENTS DE L'ÉCRAN", settings.ScreenShake > 0f, on => settings.SetScreenShake(on ? 1f : 0f));

        // De quoi juger sur pièce : les couleurs dont le jeu se sert pour dire quelque chose.
        var samples = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        samples.AddThemeConstantOverride("separation", 10);
        foreach ((string text, Color color) in new[] { ("TOI", new Color(0.42f, 0.75f, 1f)), ("ENNEMI", new Color(0.95f, 0.32f, 0.3f)), ("SOIN", new Color(0.4f, 0.85f, 0.45f)), ("OR", new Color(1f, 0.8f, 0.35f)) })
        {
            samples.AddChild(new Label { Text = text }.Tint(color));
        }

        box.AddChild(samples);
        return box;
    }

    private static string LanguageText(GameLanguage language) => "LANGUE / LANGUAGE  ·  " + (language == GameLanguage.English ? "ENGLISH" : "FRANÇAIS");

    private static string ColorsText(ColorAid aid) => "COULEURS  ·  " + aid switch
    {
        ColorAid.Red => "ROUGE RENFORCÉ",
        ColorAid.Green => "VERT RENFORCÉ",
        ColorAid.Blue => "BLEU RENFORCÉ",
        _ => "NORMALES",
    };

    private static string QualityText(GraphicsQuality quality) => "FINESSE  ·  " + quality switch
    {
        GraphicsQuality.Light => "LÉGÈRE",
        GraphicsQuality.Balanced => "ÉQUILIBRÉE",
        _ => "FINE",
    };

    private static string UpscalingText(Upscaling upscaling) => "DÉFINITION  ·  " + upscaling switch
    {
        Upscaling.Fsr2Quality => "FSR 2, QUALITÉ",
        Upscaling.Fsr2Performance => "FSR 2, PERFORMANCE",
        Upscaling.Super => "SUPÉRIEURE ×1,25",
        _ => "ENTIÈRE",
    };

    private static string SmoothingText(Smoothing smoothing) => "ANTICRÉNELAGE  ·  " + smoothing switch
    {
        Smoothing.Fxaa => "FXAA",
        Smoothing.Smaa => "SMAA",
        Smoothing.Msaa => "MSAA ×4",
        Smoothing.Taa => "TAA",
        _ => "AUCUN",
    };

    private static string FoliageText(Foliage foliage) => foliage switch
    {
        Foliage.None => "HERBE  ·  AUCUNE",
        Foliage.Sparse => "HERBE  ·  CLAIRSEMÉE",
        _ => "HERBE  ·  FOURNIE",
    };

    private static string LimitText(int limit) => "IMAGES PAR SECONDE  ·  " + (limit == 0 ? "CELLES DE L'ÉCRAN" : $"{limit} AU PLUS");

    private static string DifficultyText(Difficulty difficulty) => "DIFFICULTÉ : " + difficulty switch
    {
        Difficulty.Gentle => "PAISIBLE",
        Difficulty.Harsh => "RUDE",
        _ => "NORMALE",
    };

    private VBoxContainer BuildKeys()
    {
        VBoxContainer box = Page();
        SettingsService settings = Game.Instance.Settings;
        AddSwitch(box, "DÉPLACEMENT AU CLAVIER", settings.KeyboardMovement, settings.SetKeyboardMovement)
            .TooltipText = "Désactivé : le héros se déplace à la souris seulement, et ces touches bougent la caméra.";
        _layout = AddButton(box, string.Empty, () =>
        {
            Game.Instance.Audio.PlayUi(UiSound.Click);
            settings.SetKeyboardLayout((KeyboardLayout)(((int)InputActions.Layout + 1) % 3));
        });
        _layout.TooltipText = "Change les lettres affichées. Les touches gardent la même place sur le clavier : ZQSD en AZERTY, WASD en QWERTY.";
        box.AddChild(new SectionTitle("TOUCHES"));

        var grid = new GridContainer { Columns = 4 };
        grid.AddThemeConstantOverride("h_separation", 14);
        grid.AddThemeConstantOverride("v_separation", 0);
        foreach ((string action, string label, _) in InputActions.Rebindable)
        {
            grid.AddChild(new Label { Text = label, ThemeTypeVariation = "MutedLabel", SizeFlagsHorizontal = SizeFlags.ExpandFill });
            Button button = AddButton(grid, string.Empty, () => Capture(action));
            button.CustomMinimumSize = new Vector2(110, 34);
            _keyButtons[action] = button;
        }

        // La liste s'allonge avec le jeu : elle défile, et la fenêtre garde sa taille.
        grid.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(0, 196), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true };
        scroll.AddChild(grid);
        box.AddChild(scroll);
        _message = new Label { ThemeTypeVariation = "MutedLabel", HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(0, 18) };
        box.AddChild(_message);
        AddButton(box, "RÉTABLIR", () =>
        {
            Game.Instance.Audio.PlayUi(UiSound.Click);
            settings.ResetKeys();
            _message.Text = "Touches d'origine rétablies.";
        }).TooltipText = "Remettre les touches d'origine.";
        return box;
    }

    private void Capture(string action)
    {
        StopCapture();
        _capturing = action;
        _keyButtons[action].Text = "…";
        _message.Text = "Appuie sur la nouvelle touche (Échap : annuler).";
        Game.Instance.Audio.PlayUi(UiSound.Select);
    }

    private void StopCapture()
    {
        _capturing = null;
        _message.Text = string.Empty;
        RefreshKeys();
    }

    private void RefreshKeys()
    {
        foreach ((string action, Button button) in _keyButtons)
        {
            button.Text = InputActions.KeyOf(action);
        }

        string detected = InputActions.DetectLayout() == KeyboardLayout.Azerty ? "AZERTY" : "QWERTY";
        _layout.Text = "CLAVIER  ·  " + InputActions.Layout switch
        {
            KeyboardLayout.Azerty => "AZERTY",
            KeyboardLayout.Qwerty => "QWERTY",
            _ => $"AUTOMATIQUE ({detected} DÉTECTÉ)",
        };
        _fast.Text = $"COMBAT RAPIDE  ({InputActions.KeyOf(InputActions.CombatSpeed)})";
    }

    private static VBoxContainer Page()
    {
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 6);
        return box;
    }

    /// <summary>Deux interrupteurs côte à côte : la page tient à l'écran, même en grands textes.</summary>
    private static HBoxContainer Pair(VBoxContainer box)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 10);
        row.ChildEnteredTree += child => ((Control)child).SizeFlagsHorizontal = SizeFlags.ExpandFill;
        box.AddChild(row);
        return row;
    }

    /// <summary>Curseur en pour cent sur une ligne (volume, luminosité), avec un son d'essai au lâcher.</summary>
    private static HSlider AddVolume(VBoxContainer box, string name, float value, Action<float> set, Action sample, float min = 0f, float max = 1f)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 14);
        var label = new Label { ThemeTypeVariation = "NoticeLabel", CustomMinimumSize = new Vector2(210, 0) };
        void Show(double v) => label.Text = $"{name}  ·  {Math.Round(v * 100)} %";
        var slider = new HSlider { MinValue = min, MaxValue = max, Step = 0.05, Value = value, CustomMinimumSize = new Vector2(240, 24), SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        Show(value);
        slider.ValueChanged += v =>
        {
            Show(v);
            set((float)v);
        };
        slider.DragEnded += _ => sample();
        row.AddChild(label);
        row.AddChild(slider);
        box.AddChild(row);
        return slider;
    }

    private static CheckButton AddSwitch(Container parent, string text, bool on, Action<bool> changed)
    {
        var button = new CheckButton { Text = text, ButtonPressed = on };
        button.Toggled += value =>
        {
            Game.Instance.Audio.PlayUi(UiSound.Click);
            changed(value);
        };
        parent.AddChild(button);
        return button;
    }

    private static Button AddButton(Container parent, string text, Action onPressed)
    {
        var button = new Button { Text = text, CustomMinimumSize = new Vector2(0, 40) }.WithGlyph();
        button.MouseEntered += () => Game.Instance.Audio.PlayUi(UiSound.Hover);
        button.Pressed += onPressed;
        parent.AddChild(button);
        return button;
    }
}
