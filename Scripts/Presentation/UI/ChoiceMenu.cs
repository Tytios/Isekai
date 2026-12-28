using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;

namespace Isekai.Presentation.UI;

/// <summary>Un choix proposé par <see cref="ChoiceMenu"/>.</summary>
/// <param name="Label">Texte du bouton.</param>
/// <param name="Action">Ce qu'il fait ; un texte renvoyé s'affiche et la fenêtre reste ouverte.</param>
/// <param name="Enabled">Grisé si faux.</param>
/// <param name="Hint">Précision, écrite sous la liste tant que ce choix est désigné.</param>
public sealed record MenuChoice(string Label, Func<string?> Action, bool Enabled = true, string Hint = "")
{
    /// <summary>Ce que ce choix demande, montré en images tant qu'il est désigné.</summary>
    public IReadOnlyList<MenuNeed> Needs { get; init; } = Array.Empty<MenuNeed>();
}

/// <summary>Une chose demandée : son image, son nom, et le compte.</summary>
/// <param name="Icon">Image ; <c>null</c> : le compte seul (de l'argent).</param>
/// <param name="Name">Nom.</param>
/// <param name="Count">« 2 / 8 ».</param>
/// <param name="Met">On a tout ce qu'il faut.</param>
public sealed record MenuNeed(Texture2D? Icon, string Name, string Count, bool Met);

/// <summary>
/// Petite fenêtre d'interaction : qui ou quoi est devant le héros, une phrase, et la liste de ce
/// qu'on peut y faire. Sert partout (habitants, groupes, monstres, feu, village), à la souris
/// comme au clavier.
/// </summary>
/// <remarks>
/// Règle de concision (charte graphique, §3.1) : une phrase, peu de boutons, et le reste à la demande. Ce qu'un choix
/// coûte ou exige ne se lit que lorsqu'on le désigne.
/// </remarks>
public partial class ChoiceMenu : CanvasLayer
{
    /// <summary>Hauteur de liste au-delà de laquelle elle défile : sept boutons, jamais tout l'écran.</summary>
    private const float ListHeight = 356f;
    private const int Gap = 6;
    private const float NeedsHeight = 88f;

    private MenuBanner _title = null!;
    private Label _text = null!;
    private VBoxContainer _choices = null!;
    private Func<IReadOnlyList<MenuChoice>> _build = Array.Empty<MenuChoice>;

    private ScrollContainer _list = null!;
    private HBoxContainer _needs = null!;
    private Label _hint = null!;
    private Button _leave = null!;
    private Func<IReadOnlyList<MenuNeed>> _always = Array.Empty<MenuNeed>;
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
        _needs = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        _needs.AddThemeConstantOverride("separation", 10);
        box.AddChild(_needs);
        _list = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true };
        box.AddChild(_list);
        _choices = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _choices.AddThemeConstantOverride("separation", Gap);
        _list.AddChild(_choices);
        _hint = new Label { ThemeTypeVariation = "MutedLabel", HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        box.AddChild(_hint);
        _leave = new Button { CustomMinimumSize = new Vector2(240, 44), SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter };
        _leave.FocusEntered += () =>
        {
            Game.Instance.Audio.PlayUi(UiSound.Hover);
            Explain(null);
        };
        _leave.Pressed += Close;
        box.AddChild(_leave);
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
    /// <param name="needs">Ce qu'il faut réunir ici, en images, quel que soit le choix désigné.</param>
    public void Open(string title, string text, Func<IReadOnlyList<MenuChoice>> choices, string art = "banner_choice", bool mustChoose = false, bool aside = false, Func<IReadOnlyList<MenuNeed>>? needs = null)
    {
        _frame.AddThemeConstantOverride("margin_right", aside ? 60 : 0);
        _window.SizeFlagsHorizontal = aside ? Control.SizeFlags.ShrinkEnd : Control.SizeFlags.ShrinkCenter;
        _window.SizeFlagsVertical = aside ? Control.SizeFlags.ShrinkCenter : Control.SizeFlags.ShrinkEnd;
        _mustChoose = mustChoose;
        _leave.Visible = !mustChoose;
        _leave.Text = $"PARTIR  ({GameTranslation.Say(InputActions.KeyOf(InputActions.Cancel))})";
        _always = needs ?? Array.Empty<MenuNeed>;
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

        IReadOnlyList<MenuChoice> choices = _build();
        float height = 0f;
        foreach (MenuChoice choice in choices)
        {
            height += Gap + Add(choice, () =>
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

        _list.Visible = choices.Count > 0;
        _list.CustomMinimumSize = new Vector2(0f, Mathf.Min(height - Gap, ListHeight));
        // La place est gardée dès l'ouverture : la fenêtre ne saute pas quand on passe d'un choix à l'autre.
        bool pictured = choices.Any(c => c.Needs.Count > 0) || _always().Count > 0;
        _needs.Visible = pictured;
        _needs.CustomMinimumSize = new Vector2(0f, pictured ? NeedsHeight : 0f);
        _hint.Visible = choices.Any(c => c.Hint.Length > 0);
        Explain(choices.Count > 0 ? choices[0] : null);
    }

    private float Add(MenuChoice choice, Action pressed)
    {
        var button = new Button { Text = choice.Label, Disabled = !choice.Enabled, CustomMinimumSize = new Vector2(0, 44) };
        button.FocusEntered += () =>
        {
            Game.Instance.Audio.PlayUi(UiSound.Hover);
            Explain(choice);
        };
        button.Pressed += pressed;
        _choices.AddChild(button);
        return button.GetCombinedMinimumSize().Y;
    }

    /// <summary>Ce que le choix désigné demande, et sa précision. Rien d'autre à lire.</summary>
    private void Explain(MenuChoice? choice)
    {
        _hint.Text = choice?.Hint ?? string.Empty;
        ItemText.Clear(_needs);
        foreach (MenuNeed need in choice is { Needs.Count: > 0 } ? choice.Needs : _always())
        {
            var chip = new VBoxContainer { CustomMinimumSize = new Vector2(118, 0), Alignment = BoxContainer.AlignmentMode.Center };
            chip.AddThemeConstantOverride("separation", 0);
            var line = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
            line.AddThemeConstantOverride("separation", 6);
            if (need.Icon is not null)
            {
                line.AddChild(new TextureRect { Texture = need.Icon, CustomMinimumSize = new Vector2(44, 44), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered });
            }

            line.AddChild(new Label { Text = need.Count, ThemeTypeVariation = "NoticeLabel", VerticalAlignment = VerticalAlignment.Center }.Tint(need.Met ? Inks.Good : Inks.Gold));
            chip.AddChild(line);
            chip.AddChild(new Label { Text = need.Name, ThemeTypeVariation = "MutedLabel", HorizontalAlignment = HorizontalAlignment.Center });
            _needs.AddChild(chip);
        }
    }
}
