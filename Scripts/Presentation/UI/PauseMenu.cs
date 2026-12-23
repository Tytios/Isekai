using System;
using Godot;
using Isekai.Core;

namespace Isekai.Presentation.UI;

/// <summary>
/// Menu de pause de l'exploration (Échap) : reprendre, options (<see cref="OptionsPanel"/>), retour au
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
    private OptionsPanel _options = null!;

    /// <summary>Le joueur a demandé le menu principal (le monde s'occupe du changement d'état).</summary>
    public event Action? MainMenuRequested;

    public bool IsOpen => Visible;

    public override void _Ready()
    {
        Layer = 10;
        Visible = false;
        ProcessMode = ProcessModeEnum.Always;

        var dim = new ColorRect { Color = new Color(0.035f, 0.022f, 0.014f, 0.75f) };
        dim.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(dim);

        var center = new CenterContainer();
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(center);

        var window = new PanelContainer { ThemeTypeVariation = "SystemWindow", CustomMinimumSize = new Vector2(560, 0) };
        center.AddChild(window);
        var stack = new VBoxContainer();
        window.AddChild(stack);

        _main = BuildMain();
        _options = new OptionsPanel { Visible = false };
        _options.Closed += () => ShowPage(options: false);
        stack.AddChild(_main);
        stack.AddChild(_options);
        WindowDressing.Dress(window);
        AddChild(new MenuFocus(window));
    }

    public override void _UnhandledInput(InputEvent inputEvent)
    {
        if (Visible && inputEvent.IsActionPressed(InputActions.Cancel))
        {
            if (_options.Visible)
            {
                _options.Back();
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
    }

    /// <summary>Ouvre directement la page des options (outil de capture « --pause=options », « --pause=keys »).</summary>
    public void OpenOptions(bool keys = false)
    {
        Open();
        ShowPage(options: true);
        _options.ShowPage(keys);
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
        box.AddChild(new MenuBanner("banner_pause", "PAUSE", 150f, 0.42f));

        AddButton(box, "REPRENDRE", Close);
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

    private static Button AddButton(Container parent, string text, Action onPressed)
    {
        var button = new Button { Text = text, CustomMinimumSize = new Vector2(0, 48) };
        button.MouseEntered += () => Game.Instance.Audio.PlayUi(UiSound.Hover);
        button.Pressed += onPressed;
        parent.AddChild(button);
        return button;
    }
}
