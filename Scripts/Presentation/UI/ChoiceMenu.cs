using System;
using System.Collections.Generic;
using Godot;
using Isekai.Core;
using Isekai.Simulation.Controls;

namespace Isekai.Presentation.UI;

/// <summary>Un choix proposé par <see cref="ChoiceMenu"/>.</summary>
/// <param name="Label">Texte du bouton.</param>
/// <param name="Action">Ce qu'il fait ; un texte renvoyé s'affiche et la fenêtre reste ouverte.</param>
/// <param name="Enabled">Grisé si faux.</param>
/// <param name="Hint">Précision affichée en infobulle.</param>
public sealed record MenuChoice(string Label, Func<string?> Action, bool Enabled = true, string Hint = "");

/// <summary>
/// Petite fenêtre d'interaction : qui ou quoi est devant le héros, une phrase, et la liste de ce
/// qu'on peut y faire. Sert partout (habitants, groupes, monstres, feu, village), à la souris
/// comme au clavier.
/// </summary>
public partial class ChoiceMenu : CanvasLayer
{
    private MenuBanner _title = null!;
    private Label _text = null!;
    private VBoxContainer _choices = null!;
    private Func<IReadOnlyList<MenuChoice>> _build = Array.Empty<MenuChoice>;

    private Label _keys = null!;
    private bool _mustChoose;
    private MarginContainer _frame = null!;
    private PanelContainer _window = null!;

    public bool IsOpen => Visible;

    public override void _Ready()
    {
        Layer = 6;
        Visible = false;

        // La fenêtre se tient en bas : on continue de voir la scène et le personnage à qui l'on parle.
        var frame = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Stop };
        frame.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        frame.AddThemeConstantOverride("margin_bottom", 70);
        AddChild(frame);
        _frame = frame;
        var window = new PanelContainer
        {
            ThemeTypeVariation = "SystemWindow",
            CustomMinimumSize = new Vector2(680, 0),
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter,
            SizeFlagsVertical = Control.SizeFlags.ShrinkEnd,
        };
        frame.AddChild(window);
        _window = window;

        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 10);
        window.AddChild(box);
        _title = new MenuBanner("banner_choice", string.Empty, 84f, 0.55f);
        box.AddChild(_title);
        _text = new Label { ThemeTypeVariation = "NoticeLabel", HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        box.AddChild(_text);
        _choices = new VBoxContainer();
        _choices.AddThemeConstantOverride("separation", 6);
        box.AddChild(_choices);
        _keys = new Label { ThemeTypeVariation = "MutedLabel", HorizontalAlignment = HorizontalAlignment.Center };
        box.AddChild(_keys);
        WindowDressing.Dress(window);
        AddChild(new MenuFocus(window));
    }

    /// <summary>Ouvre la fenêtre.</summary>
    /// <param name="title">Nom de la personne ou du lieu.</param>
    /// <param name="text">Phrase d'accueil.</param>
    /// <param name="choices">Choix, relus après chaque action (prix, disponibilité).</param>
    /// <param name="art">Illustration du bandeau.</param>
    /// <param name="mustChoose">Impossible de fermer sans choisir (retour après une défaite).</param>
    /// <param name="aside">Fenêtre à droite : la personne à qui l'on parle reste en vue.</param>
    public void Open(string title, string text, Func<IReadOnlyList<MenuChoice>> choices, string art = "banner_choice", bool mustChoose = false, bool aside = false)
    {
        _frame.AddThemeConstantOverride("margin_right", aside ? 60 : 0);
        _window.SizeFlagsHorizontal = aside ? Control.SizeFlags.ShrinkEnd : Control.SizeFlags.ShrinkCenter;
        _window.SizeFlagsVertical = aside ? Control.SizeFlags.ShrinkCenter : Control.SizeFlags.ShrinkEnd;
        _mustChoose = mustChoose;
        _keys.Text = (InputActions.OnPad ? $"{Game.Instance.Pad.NameOf(PadContext.Menu, PadOrder.Confirm)} : VALIDER" : $"FLÈCHES OU {InputActions.KeyOf(InputActions.MoveForward)}{InputActions.KeyOf(InputActions.MoveBack)} : CHOISIR   ·   ENTRÉE OU E : VALIDER") + (mustChoose ? string.Empty : $"   ·   {InputActions.KeyOf(InputActions.Cancel)} : FERMER");
        _title.Title = title;
        _title.Show(art, 0.55f);
        _text.Text = text;
        _build = choices;
        Visible = true;
        Game.Instance.Audio.PlayUi(UiSound.Notice);
        Refresh();
    }

    public void Close()
    {
        if (Visible)
        {
            Visible = false;
            Game.Instance.Audio.PlayUi(UiSound.Cancel);
        }
    }

    public override void _UnhandledInput(InputEvent inputEvent)
    {
        if (Visible && !_mustChoose && inputEvent.IsActionPressed(InputActions.Cancel))
        {
            Close();
            GetViewport().SetInputAsHandled();
        }
    }

    private void Refresh()
    {
        foreach (Node child in _choices.GetChildren())
        {
            child.QueueFree();
        }

        foreach (MenuChoice choice in _build())
        {
            Add(choice.Label, choice.Enabled, choice.Hint, () =>
            {
                Game.Instance.Audio.PlayUi(UiSound.Confirm);
                // Fermée avant l'action : elle peut ouvrir une autre fenêtre, ou rouvrir celle-ci.
                Visible = false;
                if (choice.Action() is { } answer)
                {
                    _text.Text = answer;
                    Visible = true;
                    Refresh();
                }
            });
        }

        if (!_mustChoose)
        {
            Add("PARTIR", true, string.Empty, Close);
        }
    }

    private void Add(string label, bool enabled, string hint, Action pressed)
    {
        var button = new Button { Text = label, Disabled = !enabled, TooltipText = hint, CustomMinimumSize = new Vector2(0, 44) };
        button.FocusEntered += () => Game.Instance.Audio.PlayUi(UiSound.Hover);
        button.Pressed += pressed;
        _choices.AddChild(button);
    }
}
