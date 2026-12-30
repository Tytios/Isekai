using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using Isekai.Core;

namespace Isekai.Presentation.UI;

/// <summary>
/// La nuit qui passe (demande de l'auteur, 30/12/2026) : la lune traverse le ciel, l'heure tourne, et ce qui est arrivé
/// au pays pendant ce temps s'écrit dessous, une ligne à la fois. Le monde a vraiment vécu ces heures-là.
/// </summary>
/// <remarks>Une touche ou un clic presse le pas : ceux qui dorment souvent n'ont pas à tout relire.</remarks>
public partial class NightScreen : CanvasLayer
{
    /// <summary>Durée d'une nuit sans nouvelle, puis de chaque nouvelle à lire.</summary>
    private const float QuietSeconds = 2.4f, LineSeconds = 1.9f;
    private const int Stars = 70;

    private Control _sky = null!;
    private Label _hour = null!;
    private Label _title = null!;
    private VBoxContainer _lines = null!;
    private float _progress;
    private bool _day;
    private bool _hurried;

    public override void _Ready()
    {
        Layer = 40;
        Visible = false;
        _sky = new Control { MouseFilter = Control.MouseFilterEnum.Stop };
        _sky.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _sky.Draw += DrawSky;
        AddChild(_sky);

        _hour = Middle(0.44f, "NoticeLabel");
        _hour.AddThemeFontSizeOverride("font_size", 44);
        _title = Middle(0.52f, "MutedLabel");
        _lines = new VBoxContainer { AnchorLeft = 0.5f, AnchorRight = 0.5f, AnchorTop = 0.60f, OffsetLeft = -430, OffsetRight = 430 };
        _lines.AddThemeConstantOverride("separation", 14);
        _sky.AddChild(_lines);
    }

    /// <summary>Fait passer les heures. L'écran est déjà noir, et le reste.</summary>
    /// <param name="from">Heure du coucher.</param>
    /// <param name="hours">Heures de sommeil.</param>
    /// <param name="title">Le jour qui se lève.</param>
    /// <param name="news">Ce qui est arrivé, déjà choisi.</param>
    public async Task Pass(double from, double hours, string title, IReadOnlyList<string> news)
    {
        foreach (Node old in _lines.GetChildren())
        {
            old.QueueFree();
        }

        (_progress, _hurried) = (0f, false);
        _day = (from + (hours / 2)) % 24 is > 7 and < 19;
        _title.Text = string.Empty;
        _sky.Modulate = new Color(1f, 1f, 1f, 0f);
        Visible = true;
        CreateTween().TweenProperty(_sky, "modulate:a", 1f, 0.4);

        float length = QuietSeconds + (LineSeconds * news.Count), passed = 0f;
        int told = 0;
        while (passed < length)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            passed += (float)GetProcessDeltaTime() * (_hurried ? 8f : 1f);
            _progress = Mathf.Min(1f, passed / length);
            _hour.Text = Simulation.Town.DayClock.Format((from + (hours * _progress)) % 24);
            if (told < news.Count && passed > 0.8f + (LineSeconds * told))
            {
                Tell(news[told++]);
            }

            _sky.QueueRedraw();
        }

        _title.Text = title;
        await ToSignal(GetTree().CreateTimer(_hurried ? 0.3 : 1.1), SceneTreeTimer.SignalName.Timeout);
        Tween away = CreateTween();
        away.TweenProperty(_sky, "modulate:a", 0f, 0.4);
        await ToSignal(away, Tween.SignalName.Finished);
        Visible = false;
    }

    public override void _Input(InputEvent inputEvent)
    {
        if (Visible && inputEvent is InputEventMouseButton { Pressed: true } or InputEventKey { Pressed: true, Echo: false } or InputEventJoypadButton { Pressed: true })
        {
            _hurried = Visible;
            if (Visible)
            {
                GetViewport().SetInputAsHandled();
            }
        }
    }

    private void Tell(string text)
    {
        var line = new Label { Text = text, HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart, Modulate = new Color(1f, 1f, 1f, 0f) };
        line.AddThemeFontSizeOverride("font_size", 21);
        _lines.AddChild(line);
        CreateTween().TweenProperty(line, "modulate:a", 1f, 0.5);
    }

    private Label Middle(float height, string style)
    {
        var label = new Label { ThemeTypeVariation = style, HorizontalAlignment = HorizontalAlignment.Center, AnchorRight = 1f, AnchorTop = height, AnchorBottom = height };
        _sky.AddChild(label);
        return label;
    }

    private void DrawSky()
    {
        Vector2 size = _sky.Size;
        _sky.DrawRect(new Rect2(Vector2.Zero, size), new Color(0.012f, 0.018f, 0.045f));
        for (int i = 0; i < Stars; i++)
        {
            // Des étoiles toujours aux mêmes places : le même ciel que la veille.
            float x = (Mathf.Sin(i * 127.1f) * 43758.5f % 1f + 1f) % 1f, y = (Mathf.Sin(i * 311.7f) * 24634.6f % 1f + 1f) % 1f;
            float shine = 0.25f + (0.35f * Mathf.Abs(Mathf.Sin((i * 1.7f) + (_progress * 9f))));
            _sky.DrawCircle(new Vector2(x * size.X, y * size.Y * 0.40f), i % 5 == 0 ? 2.2f : 1.3f, new Color(0.80f, 0.88f, 1f, _day ? shine * 0.2f : shine), true, -1f, true);
        }

        float along = Mathf.Lerp(0.12f, 0.88f, _progress);
        var at = new Vector2(along * size.X, size.Y * (0.34f - (0.20f * Mathf.Sin(along * Mathf.Pi))));
        Color glow = _day ? new Color(1f, 0.80f, 0.45f) : new Color(0.70f, 0.82f, 1f);
        for (int ring = 6; ring > 0; ring--)
        {
            _sky.DrawCircle(at, 30f + (ring * 9f), glow with { A = 0.035f }, true, -1f, true);
        }

        _sky.DrawCircle(at, 30f, glow.Lightened(0.45f), true, -1f, true);
        if (!_day)
        {
            _sky.DrawCircle(at + new Vector2(13f, -7f), 26f, new Color(0.03f, 0.045f, 0.09f), true, -1f, true);
        }
    }
}
