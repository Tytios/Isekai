using System;
using System.Collections.Generic;
using Godot;
using Isekai.Core;
using Isekai.Simulation.Controls;
using Isekai.Simulation.World;

namespace Isekai.Presentation.UI;

/// <summary>Pages des options.</summary>
public enum OptionsPage
{
    General,
    Display,
    Comfort,
    Keys,
}

/// <summary>
/// Les options, partagées par le menu principal et le menu de pause : une page générale, une
/// d'affichage et une de commandes (déplacement au clavier, disposition, touches).
/// </summary>
public partial class OptionsPanel : VBoxContainer
{
    private readonly Dictionary<string, Button> _keyButtons = new();
    private VBoxContainer _general = null!;
    private VBoxContainer _display = null!;
    private VBoxContainer _comfort = null!;
    private VBoxContainer _keys = null!;
    private Button _layout = null!;
    private CheckButton _fast = null!;
    private Label _message = null!;
    private string? _capturing;

    /// <summary>Le joueur quitte les options.</summary>
    public event Action? Closed;

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(620, 0);
        AddChild(_general = BuildGeneral());
        AddChild(_display = BuildDisplay());
        AddChild(_comfort = BuildComfort());
        AddChild(_keys = BuildKeys());
        ShowPage(OptionsPage.General);
        InputActions.Changed += RefreshKeys;
        RefreshKeys();
    }

    public override void _ExitTree() => InputActions.Changed -= RefreshKeys;

    public void ShowPage(OptionsPage page)
    {
        _general.Visible = page == OptionsPage.General;
        _display.Visible = page == OptionsPage.Display;
        _comfort.Visible = page == OptionsPage.Comfort;
        _keys.Visible = page == OptionsPage.Keys;
        StopCapture();
    }

    /// <summary>Retour d'une page (Échap) : des commandes aux options, puis hors des options.</summary>
    public void Back()
    {
        Game.Instance.Audio.PlayUi(UiSound.Cancel);
        if (!_general.Visible)
        {
            ShowPage(OptionsPage.General);
        }
        else
        {
            Closed?.Invoke();
        }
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
        VBoxContainer box = Page("OPTIONS");
        SettingsService settings = Game.Instance.Settings;
        box.AddChild(new SectionTitle("SON"));
        AddVolume(box, "GÉNÉRAL", settings.MasterVolume, settings.SetMasterVolume, () => Game.Instance.Audio.PlayUi(UiSound.Select));
        AddVolume(box, "MUSIQUE", settings.MusicVolume, settings.SetMusicVolume, () => { });
        AddVolume(box, "BRUITAGES", settings.EffectsVolume, settings.SetEffectsVolume, () => Game.Instance.Audio.Play(Sfx.Hit));
        AddVolume(box, "INTERFACE", settings.InterfaceVolume, settings.SetInterfaceVolume, () => Game.Instance.Audio.PlayUi(UiSound.Select));

        box.AddChild(new SectionTitle("COMBAT"));
        Button difficulty = null!;
        difficulty = AddButton(box, DifficultyText(settings.Difficulty), () =>
        {
            Game.Instance.Audio.PlayUi(UiSound.Click);
            settings.SetDifficulty((Difficulty)(((int)settings.Difficulty + 1) % 3));
            difficulty.Text = DifficultyText(settings.Difficulty);
        });
        difficulty.TooltipText = "Force des coups des monstres, score à battre dans les ruines, niveau des alphas qui les gardent. Se change à tout moment.";
        _fast = AddSwitch(box, "COMBAT RAPIDE", settings.FastCombat, settings.SetFastCombat);
        AddSwitch(box, "PARADE : FENÊTRES LARGES", settings.WideReactionWindows, settings.SetWideReactionWindows);
        AddSwitch(box, "PARADE AUTOMATIQUE (JAMAIS PARFAITE)", settings.AutoReactions, settings.SetAutoReactions);
        box.AddChild(new SectionTitle("AUTRES RÉGLAGES"));
        AddButton(box, "AFFICHAGE", () =>
        {
            Game.Instance.Audio.PlayUi(UiSound.Click);
            ShowPage(OptionsPage.Display);
        });
        AddButton(box, "CONFORT DE LECTURE", () =>
        {
            Game.Instance.Audio.PlayUi(UiSound.Click);
            ShowPage(OptionsPage.Comfort);
        });
        AddButton(box, "COMMANDES", () =>
        {
            Game.Instance.Audio.PlayUi(UiSound.Click);
            ShowPage(OptionsPage.Keys);
        });
        AddButton(box, "RETOUR", Back);
        return box;
    }

    private VBoxContainer BuildDisplay()
    {
        VBoxContainer box = Page("AFFICHAGE");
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

        AddSwitch(box, "RALENTI SUR LE COUP FATAL", settings.Finishers, settings.SetFinishers);
        box.AddChild(new SectionTitle("IMAGE"));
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
        quality.TooltipText = "Ombres, brume et lumière. Choisit aussi la définition et l'anticrénelage conseillés, que tu peux changer ensuite.";
        upscaling = AddButton(box, string.Empty, () =>
        {
            Game.Instance.Audio.PlayUi(UiSound.Click);
            settings.SetUpscaling((Upscaling)(((int)settings.Upscaling + 1) % 5));
            Show();
        });
        upscaling.TooltipText = "FSR calcule une image plus petite puis l'agrandit. FSR 2 la reconstruit à partir des précédentes : plus net, un peu plus lourd. Marche sur toutes les cartes graphiques.";
        smoothing = AddButton(box, string.Empty, () =>
        {
            Game.Instance.Audio.PlayUi(UiSound.Click);
            settings.SetSmoothing((Smoothing)(((int)settings.Smoothing + 1) % 5));
            Show();
        });
        smoothing.TooltipText = "Adoucit les bords en escalier. MSAA est le plus net ; FXAA le plus léger ; TAA le plus lisse, avec un léger flou en mouvement.";
        Show();
        AddSwitch(box, "LUMIÈRE GLOBALE (GOURMANDE)", settings.GlobalLight, settings.SetGlobalLight)
            .TooltipText = "La lumière rebondit sur le décor et en prend la couleur. Pour une carte graphique solide : à couper si le jeu ralentit.";
        AddSwitch(box, "FLOU D'ARRIÈRE-PLAN", settings.SoftBackdrop, settings.SetSoftBackdrop)
            .TooltipText = "Quand tu parles à quelqu'un, et sur les grands coups. Éteint en finesse légère.";
        Button limit = null!;
        limit = AddButton(box, LimitText(settings.FrameLimit), () =>
        {
            Game.Instance.Audio.PlayUi(UiSound.Click);
            settings.SetFrameLimit(settings.FrameLimit switch { 0 => 60, 60 => 30, _ => 0 });
            limit.Text = LimitText(settings.FrameLimit);
        });
        box.AddChild(new Label
        {
            ThemeTypeVariation = "MutedLabel",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Text = "Si le jeu rame : finesse légère, ou FSR. Limiter les images par seconde fait moins chauffer un ordinateur portable.",
        });
        AddButton(box, "RETOUR", Back);
        return box;
    }

    private VBoxContainer BuildComfort()
    {
        VBoxContainer box = Page("CONFORT DE LECTURE");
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
        box.AddChild(new SectionTitle("JOURNAL DE PARTIE"));
        AddSwitch(box, "NOTER MA PARTIE", settings.Journal, settings.SetJournal)
            .TooltipText = "Le jeu note le temps de chaque étape, tes combats et tes cartes, dans un fichier de cet ordinateur. Rien n'est envoyé.";
        AddButton(box, "OUVRIR LE DOSSIER DU JOURNAL", () =>
        {
            Game.Instance.Audio.PlayUi(UiSound.Click);
            string folder = World.WorldController.JournalFolder;
            System.IO.Directory.CreateDirectory(folder);
            OS.ShellOpen(folder);
        });
        AddButton(box, "RETOUR", Back);
        return box;
    }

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
        Upscaling.Fsr1 => "FSR 1",
        Upscaling.Fsr2Quality => "FSR 2, QUALITÉ",
        Upscaling.Fsr2Balanced => "FSR 2, ÉQUILIBRÉ",
        Upscaling.Fsr2Performance => "FSR 2, PERFORMANCE",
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

    private static string LimitText(int limit) => "IMAGES PAR SECONDE  ·  " + (limit == 0 ? "CELLES DE L'ÉCRAN" : $"{limit} AU PLUS");

    private static string DifficultyText(Difficulty difficulty) => "DIFFICULTÉ : " + difficulty switch
    {
        Difficulty.Gentle => "PAISIBLE",
        Difficulty.Harsh => "RUDE",
        _ => "NORMALE",
    };

    private VBoxContainer BuildKeys()
    {
        VBoxContainer box = Page("COMMANDES");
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
        var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(0, 470), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true };
        scroll.AddChild(grid);
        box.AddChild(scroll);
        _message = new Label { ThemeTypeVariation = "MutedLabel", HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(0, 18) };
        box.AddChild(_message);
        var bottom = new HBoxContainer();
        bottom.AddThemeConstantOverride("separation", 10);
        box.AddChild(bottom);
        AddButton(bottom, "RÉTABLIR LES TOUCHES", () =>
        {
            Game.Instance.Audio.PlayUi(UiSound.Click);
            settings.ResetKeys();
            _message.Text = "Touches d'origine rétablies.";
        }).SizeFlagsHorizontal = SizeFlags.ExpandFill;
        AddButton(bottom, "RETOUR", Back).SizeFlagsHorizontal = SizeFlags.ExpandFill;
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

    private static VBoxContainer Page(string title)
    {
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 6);
        box.AddChild(new MenuBanner("banner_options", title, 76f, 0.5f));
        return box;
    }

    /// <summary>Curseur de volume sur une ligne, avec un son d'essai au lâcher.</summary>
    private static void AddVolume(VBoxContainer box, string name, float value, Action<float> set, Action sample)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 14);
        var label = new Label { ThemeTypeVariation = "NoticeLabel", CustomMinimumSize = new Vector2(210, 0) };
        void Show(double v) => label.Text = $"{name}  ·  {Math.Round(v * 100)} %";
        var slider = new HSlider { MinValue = 0, MaxValue = 1, Step = 0.05, Value = value, CustomMinimumSize = new Vector2(240, 24), SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter };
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
        var button = new Button { Text = text, CustomMinimumSize = new Vector2(0, 40) };
        button.MouseEntered += () => Game.Instance.Audio.PlayUi(UiSound.Hover);
        button.Pressed += onPressed;
        parent.AddChild(button);
        return button;
    }
}
