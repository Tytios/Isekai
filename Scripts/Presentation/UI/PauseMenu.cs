using System;
using Godot;
using Isekai.Core;

namespace Isekai.Presentation.UI;

/// <summary>
/// Menu de pause de l'exploration (Échap) : reprendre, options (volume, plein écran), retour au
/// menu principal ou quitter le jeu.
/// </summary>
/// <remarks>
/// Il met l'arbre de scène en pause (<see cref="SceneTree.Paused"/>) : le monde, les monstres et
/// les sauvegardes en marchant s'arrêtent ; lui seul continue (<see cref="Node.ProcessModeEnum.Always"/>).
/// Le retour au menu et la sortie passent par la sauvegarde automatique du monde (à sa fermeture).
/// </remarks>
public partial class PauseMenu : CanvasLayer
{
    private Control _main = null!;
    private Control _options = null!;
    private Button _resumeButton = null!;

    /// <summary>Le joueur a demandé le menu principal (le monde s'occupe du changement d'état).</summary>
    public event Action? MainMenuRequested;

    public bool IsOpen => Visible;

    public override void _Ready()
    {
        Layer = 10;
        Visible = false;
        ProcessMode = ProcessModeEnum.Always;

        var dim = new ColorRect { Color = new Color(0.02f, 0.03f, 0.08f, 0.75f) };
        dim.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(dim);

        var center = new CenterContainer();
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(center);

        var window = new PanelContainer { ThemeTypeVariation = "SystemWindow", CustomMinimumSize = new Vector2(460, 0) };
        center.AddChild(window);
        var stack = new VBoxContainer();
        window.AddChild(stack);

        _main = BuildMain();
        _options = BuildOptions();
        stack.AddChild(_main);
        stack.AddChild(_options);
    }

    public override void _UnhandledInput(InputEvent inputEvent)
    {
        if (Visible && inputEvent.IsActionPressed(InputActions.Cancel))
        {
            if (_options.Visible)
            {
                ShowPage(options: false);
            }
            else
            {
                Close();
            }

            GetViewport().SetInputAsHandled();
        }
    }

    public void Open()
    {
        Visible = true;
        ShowPage(options: false);
        GetTree().Paused = true;
        Game.Instance.Audio.PlayUi(UiSound.Notice);
        _resumeButton.GrabFocus();
    }

    /// <summary>Ouvre directement la page des options (outil de capture « --pause=options »).</summary>
    public void OpenOptions()
    {
        Open();
        ShowPage(options: true);
    }

    public void Close()
    {
        if (!Visible)
        {
            return;
        }

        Visible = false;
        GetTree().Paused = false;
        Game.Instance.Audio.PlayUi(UiSound.Cancel);
    }

    public override void _ExitTree()
    {
        // Ne jamais laisser le jeu en pause derrière soi (changement de scène depuis le menu).
        if (Visible && IsInsideTree())
        {
            GetTree().Paused = false;
        }
    }

    private void ShowPage(bool options)
    {
        _main.Visible = !options;
        _options.Visible = options;
    }

    private Control BuildMain()
    {
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 12);
        box.AddChild(new Label { Text = "[ PAUSE ]", ThemeTypeVariation = "HeaderLabel", HorizontalAlignment = HorizontalAlignment.Center });
        box.AddChild(new HSeparator());

        _resumeButton = AddButton(box, "REPRENDRE", Close);
        AddButton(box, "OPTIONS", () =>
        {
            Game.Instance.Audio.PlayUi(UiSound.Click);
            ShowPage(options: true);
        });
        AddButton(box, "MENU PRINCIPAL", () =>
        {
            GetTree().Paused = false;
            Visible = false;
            MainMenuRequested?.Invoke();
        });
        AddButton(box, "QUITTER LE JEU", () =>
        {
            GetTree().Paused = false;
            Game.Instance.Quit();
        });
        box.AddChild(new Label { Text = "La partie est sauvegardée automatiquement.", ThemeTypeVariation = "MutedLabel", HorizontalAlignment = HorizontalAlignment.Center });
        return box;
    }

    private Control BuildOptions()
    {
        var box = new VBoxContainer { Visible = false };
        box.AddThemeConstantOverride("separation", 12);
        box.AddChild(new Label { Text = "[ OPTIONS ]", ThemeTypeVariation = "HeaderLabel", HorizontalAlignment = HorizontalAlignment.Center });
        box.AddChild(new HSeparator());

        SettingsService settings = Game.Instance.Settings;
        var volumeLabel = new Label { ThemeTypeVariation = "NoticeLabel" };
        void ShowVolume(double value) => volumeLabel.Text = $"VOLUME  ·  {Math.Round(value * 100)} %";
        var volume = new HSlider { MinValue = 0, MaxValue = 1, Step = 0.05, Value = settings.MasterVolume, CustomMinimumSize = new Vector2(0, 28) };
        ShowVolume(volume.Value);
        volume.ValueChanged += value =>
        {
            ShowVolume(value);
            settings.SetMasterVolume((float)value);
        };
        // Petit son au lâcher du curseur, pour entendre le nouveau volume.
        volume.DragEnded += _ => Game.Instance.Audio.PlayUi(UiSound.Select);
        box.AddChild(volumeLabel);
        box.AddChild(volume);

        var fullscreen = new CheckButton { Text = "PLEIN ÉCRAN", ButtonPressed = settings.Fullscreen, FocusMode = Control.FocusModeEnum.None };
        fullscreen.Toggled += on =>
        {
            Game.Instance.Audio.PlayUi(UiSound.Click);
            settings.SetFullscreen(on);
        };
        box.AddChild(fullscreen);

        var shake = new CheckButton { Text = "TREMBLEMENTS DE L'ÉCRAN", ButtonPressed = settings.ScreenShake > 0f, FocusMode = Control.FocusModeEnum.None };
        shake.Toggled += on =>
        {
            Game.Instance.Audio.PlayUi(UiSound.Click);
            settings.SetScreenShake(on ? 1f : 0f);
        };
        box.AddChild(shake);

        var fast = new CheckButton { Text = "COMBAT RAPIDE  (V)", ButtonPressed = settings.FastCombat, FocusMode = Control.FocusModeEnum.None };
        fast.Toggled += on =>
        {
            Game.Instance.Audio.PlayUi(UiSound.Click);
            settings.SetFastCombat(on);
        };
        box.AddChild(fast);

        var wide = new CheckButton { Text = "PARADE : FENÊTRES LARGES", ButtonPressed = settings.WideReactionWindows, FocusMode = Control.FocusModeEnum.None };
        wide.Toggled += on =>
        {
            Game.Instance.Audio.PlayUi(UiSound.Click);
            settings.SetWideReactionWindows(on);
        };
        box.AddChild(wide);

        var auto = new CheckButton { Text = "PARADE AUTOMATIQUE (JAMAIS PARFAITE)", ButtonPressed = settings.AutoReactions, FocusMode = Control.FocusModeEnum.None };
        auto.Toggled += on =>
        {
            Game.Instance.Audio.PlayUi(UiSound.Click);
            settings.SetAutoReactions(on);
        };
        box.AddChild(auto);

        AddButton(box, "RETOUR", () =>
        {
            Game.Instance.Audio.PlayUi(UiSound.Cancel);
            ShowPage(options: false);
        });
        return box;
    }

    private static Button AddButton(Container parent, string text, Action onPressed)
    {
        var button = new Button { Text = text, CustomMinimumSize = new Vector2(0, 48) };
        button.MouseEntered += () => Game.Instance.Audio.PlayUi(UiSound.Hover);
        button.Pressed += onPressed;
        parent.AddChild(button);
        return button;
    }
}
