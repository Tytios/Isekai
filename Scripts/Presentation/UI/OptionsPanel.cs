using System;
using System.Collections.Generic;
using Godot;
using Isekai.Core;
using Isekai.Simulation.Controls;
using Isekai.Simulation.World;

namespace Isekai.Presentation.UI;

/// <summary>
/// Les options, partagées par le menu principal et le menu de pause : une page générale et une page
/// de commandes (déplacement au clavier, disposition, touches).
/// </summary>
public partial class OptionsPanel : VBoxContainer
{
    private readonly Dictionary<string, Button> _keyButtons = new();
    private VBoxContainer _general = null!;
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
        AddChild(_keys = BuildKeys());
        ShowPage(keys: false);
        InputActions.Changed += RefreshKeys;
        RefreshKeys();
    }

    public override void _ExitTree() => InputActions.Changed -= RefreshKeys;

    /// <summary>Page des commandes ou page générale.</summary>
    public void ShowPage(bool keys)
    {
        _general.Visible = !keys;
        _keys.Visible = keys;
        StopCapture();
    }

    /// <summary>Retour d'une page (Échap) : des commandes aux options, puis hors des options.</summary>
    public void Back()
    {
        Game.Instance.Audio.PlayUi(UiSound.Cancel);
        if (_keys.Visible)
        {
            ShowPage(keys: false);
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

        box.AddChild(new SectionTitle("AFFICHAGE"));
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
        AddSwitch(box, "TREMBLEMENTS DE L'ÉCRAN", settings.ScreenShake > 0f, on => settings.SetScreenShake(on ? 1f : 0f));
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
        AddButton(box, "COMMANDES ET CLAVIER", () =>
        {
            Game.Instance.Audio.PlayUi(UiSound.Click);
            ShowPage(keys: true);
        });
        AddButton(box, "RETOUR", Back);
        return box;
    }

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
        grid.AddThemeConstantOverride("v_separation", 4);
        foreach ((string action, string label, _) in InputActions.Rebindable)
        {
            grid.AddChild(new Label { Text = label, ThemeTypeVariation = "MutedLabel", SizeFlagsHorizontal = SizeFlags.ExpandFill });
            Button button = AddButton(grid, string.Empty, () => Capture(action));
            button.CustomMinimumSize = new Vector2(110, 38);
            _keyButtons[action] = button;
        }

        box.AddChild(grid);
        _message = new Label { ThemeTypeVariation = "MutedLabel", HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(0, 26) };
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
