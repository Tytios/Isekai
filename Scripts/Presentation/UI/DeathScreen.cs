using System;
using System.Collections.Generic;
using Godot;
using Isekai.Core;

namespace Isekai.Presentation.UI;

/// <summary>
/// Écran de mort (§13) : le monde s'éteint, « TU ES MORT », puis le choix du réveil. Tant qu'il est
/// là, on ne voit rien d'autre : le héros n'est ramené nulle part avant que le joueur ait choisi.
/// </summary>
public partial class DeathScreen : CanvasLayer
{
    private const double FadeIn = 1.1;
    private const double FadeOut = 1.1;

    private Control _root = null!;
    private Label _title = null!;
    private Label _cause = null!;
    private Label _text = null!;
    private VBoxContainer _choices = null!;
    private Tween? _tween;
    private bool _leaving;

    /// <summary>L'écran attend un choix, ou s'installe : le monde ne bouge plus.</summary>
    public bool IsOpen => Visible && !_leaving;

    public override void _Ready()
    {
        Layer = 20;
        Visible = false;
        _root = new Control { MouseFilter = Control.MouseFilterEnum.Stop };
        _root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_root);

        var black = new ColorRect { Color = new Color(0.004f, 0.006f, 0.014f) };
        black.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _root.AddChild(black);
        var art = new TextureRect
        {
            Texture = GD.Load<Texture2D>("res://Assets/Textures/Menus/banner_death.png"),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            Modulate = new Color(0.55f, 0.42f, 0.5f, 0.32f),
        };
        art.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _root.AddChild(art);

        var center = new CenterContainer();
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _root.AddChild(center);
        var box = new VBoxContainer { CustomMinimumSize = new Vector2(760, 0) };
        box.AddThemeConstantOverride("separation", 14);
        center.AddChild(box);
        _title = new Label { Text = "TU ES MORT", ThemeTypeVariation = "TitleLabel", HorizontalAlignment = HorizontalAlignment.Center };
        _title.AddThemeFontSizeOverride("font_size", 104);
        _title.AddThemeColorOverride("font_color", new Color(1f, 0.302f, 0.369f));
        _title.AddThemeColorOverride("font_shadow_color", new Color(1f, 0.1f, 0.2f, 0.35f));
        _title.AddThemeConstantOverride("shadow_outline_size", 28);
        box.AddChild(_title);
        _cause = new Label { ThemeTypeVariation = "MutedLabel", HorizontalAlignment = HorizontalAlignment.Center };
        box.AddChild(_cause);
        _text = new Label { ThemeTypeVariation = "NoticeLabel", HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        box.AddChild(_text);
        _choices = new VBoxContainer();
        _choices.AddThemeConstantOverride("separation", 8);
        box.AddChild(_choices);
        AddChild(new MenuFocus(_choices));
    }

    /// <summary>Le héros vient de tomber : tout s'éteint et le titre apparaît.</summary>
    /// <param name="cause">Ce qui l'a tué.</param>
    /// <param name="faint">Il s'évanouit seulement (premiers jours).</param>
    public void Begin(string cause, bool faint = false)
    {
        Clear();
        _title.Text = faint ? "TU T'ÉVANOUIS" : "TU ES MORT";
        _leaving = false;
        _cause.Text = cause.ToUpperInvariant();
        _text.Text = string.Empty;
        Visible = true;
        _root.Modulate = Colors.White with { A = 0f };
        _title.Modulate = Colors.White with { A = 0f };
        _cause.Modulate = Colors.White with { A = 0f };
        _tween?.Kill();
        // Les fondus suivent le temps réel : le ralenti du coup fatal ne les étire pas.
        _tween = CreateTween().SetIgnoreTimeScale(true);
        _tween.TweenProperty(_root, "modulate:a", 1f, FadeIn);
        _tween.TweenProperty(_title, "modulate:a", 1f, 0.7);
        _tween.TweenProperty(_cause, "modulate:a", 1f, 0.4);
    }

    /// <summary>Propose les réveils possibles.</summary>
    public void Ask(string text, IReadOnlyList<MenuChoice> choices)
    {
        if (!Visible || _leaving)
        {
            Begin(string.Empty);
        }

        Clear();
        _text.Text = text;
        foreach (MenuChoice choice in choices)
        {
            var button = new Button { Text = choice.Label, Disabled = !choice.Enabled, CustomMinimumSize = new Vector2(0, 50) }.WithGlyph();
            button.FocusEntered += () => Game.Instance.Audio.PlayUi(UiSound.Hover);
            button.Pressed += () =>
            {
                Game.Instance.Audio.PlayUi(UiSound.Confirm);
                Leave(choice.Action);
            };
            _choices.AddChild(button);
            _choices.AddChild(new Label { Text = choice.Hint, ThemeTypeVariation = "MutedLabel", HorizontalAlignment = HorizontalAlignment.Center });
        }
    }

    /// <summary>Le réveil a lieu derrière l'écran noir, puis le jour revient.</summary>
    private void Leave(Func<string?> wakeUp)
    {
        if (_leaving)
        {
            return;
        }

        _leaving = true;
        Clear();
        wakeUp();
        Close();
    }

    /// <summary>Rend la vue sur le monde.</summary>
    public void Close()
    {
        _leaving = true;
        _tween?.Kill();
        _tween = CreateTween().SetIgnoreTimeScale(true);
        _tween.TweenProperty(_root, "modulate:a", 0f, FadeOut).SetDelay(0.15);
        _tween.TweenCallback(Callable.From(() =>
        {
            Visible = false;
            _leaving = false;
        }));
    }

    private void Clear()
    {
        foreach (Node child in _choices.GetChildren())
        {
            child.QueueFree();
        }
    }
}
