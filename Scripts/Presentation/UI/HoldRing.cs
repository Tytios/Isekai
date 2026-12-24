using Godot;
using Isekai.Core;

namespace Isekai.Presentation.UI;

/// <summary>
/// La touche à garder appuyée, posée sur ce qu'on vise : un cercle qui se remplit. Il n'affiche que ce qu'on lui
/// donne ; le temps est compté par <see cref="Isekai.Simulation.Feel.HoldGauge"/>.
/// </summary>
public partial class HoldRing : Control
{
    private const float Radius = 25f;

    private Label _key = null!;
    private float _level;
    private Color _color = Inks.Gold;
    private Tween? _pop;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        Visible = false;
        _key = new Label { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore, Position = new Vector2(-40f, -20f), Size = new Vector2(80f, 40f) };
        _key.AddThemeConstantOverride("outline_size", 6);
        _key.AddThemeColorOverride("font_outline_color", Inks.Outline);
        AddChild(_key);
    }

    /// <summary>Le cercle à cet endroit de l'écran, rempli jusque-là.</summary>
    public void Place(Vector2 at, float level, Color color)
    {
        Position = at;
        _color = color;
        _level = level;
        _key.Text = InputActions.KeyOf(InputActions.Interact);
        _key.AddThemeFontSizeOverride("font_size", _key.Text.Length > 2 ? 13 : 24);
        Visible = true;
        QueueRedraw();
    }

    /// <summary>C'est fait : le cercle éclate, puis disparaît.</summary>
    public void Pop()
    {
        _pop?.Kill();
        Scale = Vector2.One * 1.45f;
        _pop = CreateTween();
        _pop.TweenProperty(this, "scale", Vector2.One, 0.16).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
    }

    public override void _Draw()
    {
        DrawCircle(Vector2.Zero, Radius + 5f, new Color(0.02f, 0.03f, 0.07f, 0.72f));
        DrawArc(Vector2.Zero, Radius, 0f, Mathf.Tau, 48, new Color(_color, 0.28f), 4f, true);
        if (_level > 0f)
        {
            float to = -Mathf.Pi / 2f + (Mathf.Tau * _level);
            DrawArc(Vector2.Zero, Radius, -Mathf.Pi / 2f, to, 48, new Color(_color, 0.35f), 11f, true);
            DrawArc(Vector2.Zero, Radius, -Mathf.Pi / 2f, to, 48, _color, 5.5f, true);
        }
    }
}
