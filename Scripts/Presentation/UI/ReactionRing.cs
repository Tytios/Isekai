using Godot;
using Isekai.Core;

namespace Isekai.Presentation.UI;

/// <summary>
/// Repère de la parade en temps réel (notes de conception §7.11) : un anneau qui se resserre
/// sur un cercle fixe. Quand ils se touchent, c'est l'impact : il faut appuyer à cet instant.
/// </summary>
/// <remarks>
/// Ce n'est qu'un affichage : le contrôleur de combat mesure le temps, note l'appui et donne ici
/// la progression (<see cref="Progress"/>) et le résultat (<see cref="ShowResult"/>).
/// </remarks>
public partial class ReactionRing : Control
{
    private const float TargetRadius = 34f;
    private const float StartRadius = 130f;

    private static readonly Color HaloColor = new(0.498f, 0.816f, 1f);
    private static readonly Color EmberColor = new(1f, 0.302f, 0.369f);

    private Label _key = null!;
    private Label _result = null!;
    private float _progress;
    private bool _wide;
    private Tween? _fade;

    /// <summary>Avancée de l'anneau : 0 à l'annonce, 1 à l'impact.</summary>
    public float Progress
    {
        get => _progress;
        set
        {
            _progress = value;
            QueueRedraw();
        }
    }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        Visible = false;
        _key = new Label { Text = InputActions.KeyOf(InputActions.React), HorizontalAlignment = HorizontalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore };
        _key.AddThemeFontSizeOverride("font_size", 16);
        _key.AddThemeConstantOverride("outline_size", 6);
        _key.AddThemeColorOverride("font_outline_color", new Color(0.027f, 0.04f, 0.07f, 0.9f));
        _key.Position = new Vector2(-60, TargetRadius + 8);
        _key.Size = new Vector2(120, 24);
        _result = new Label { HorizontalAlignment = HorizontalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore, Visible = false };
        _result.AddThemeFontSizeOverride("font_size", 30);
        _result.AddThemeConstantOverride("outline_size", 10);
        _result.AddThemeColorOverride("font_outline_color", new Color(0.027f, 0.04f, 0.07f, 0.95f));
        _result.Position = new Vector2(-200, -TargetRadius - 52);
        _result.Size = new Vector2(400, 40);
        AddChild(_key);
        AddChild(_result);
    }

    /// <summary>Fait apparaître l'anneau, grand ouvert, centré sur <see cref="Control.Position"/>.</summary>
    public void Begin(bool wide)
    {
        _fade?.Kill();
        _wide = wide;
        Modulate = Colors.White;
        Scale = Vector2.One;
        _result.Visible = false;
        _key.Visible = true;
        Progress = 0f;
        Visible = true;
    }

    /// <summary>Affiche le verdict, puis s'efface.</summary>
    public void ShowResult(string text, Color color)
    {
        _key.Visible = false;
        _result.Text = text;
        _result.AddThemeColorOverride("font_color", color);
        _result.Visible = true;
        Progress = 1f;

        // Petit « pop » du verdict, puis fondu.
        _fade?.Kill();
        Scale = Vector2.One * 1.25f;
        _fade = CreateTween();
        _fade.TweenProperty(this, "scale", Vector2.One, 0.12).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        _fade.TweenInterval(0.45);
        _fade.TweenProperty(this, "modulate:a", 0f, 0.25);
        _fade.TweenCallback(Callable.From(() => Visible = false));
    }

    public override void _Draw()
    {
        float t = Mathf.Clamp(_progress, 0f, 1f);
        // La zone tolérée (plus épaisse avec les fenêtres larges) entoure le cercle cible.
        float band = _wide ? 9f : 5f;
        DrawCircle(Vector2.Zero, TargetRadius + band, new Color(HaloColor, 0.12f));
        DrawArc(Vector2.Zero, TargetRadius, 0f, Mathf.Tau, 48, new Color(1f, 1f, 1f, 0.9f), 3f, true);

        if (_result.Visible)
        {
            return;
        }

        // L'anneau mobile rougit en approchant : le moment d'agir se lit sans regarder le texte.
        float radius = Mathf.Lerp(StartRadius, TargetRadius, t);
        Color color = HaloColor.Lerp(EmberColor, t * t);
        DrawArc(Vector2.Zero, radius, 0f, Mathf.Tau, 64, new Color(color, 0.35f + 0.65f * t), 4f, true);
    }
}
