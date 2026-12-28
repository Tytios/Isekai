using System;
using System.Collections.Generic;
using Godot;
using Isekai.Core;

namespace Isekai.Presentation.UI;

/// <summary>
/// Le geste en temps réel (parade, enchaînement ; notes de conception §7.11) : une bande dorée, fixe, et un anneau
/// clair qui se resserre dessus. On appuie quand l'anneau est dans la bande ; en son milieu, c'est parfait.
/// </summary>
/// <remarks>
/// <para>
/// La bande ne triche pas : l'anneau avance à vitesse constante, et la largeur de la bande est exactement la distance
/// qu'il parcourt pendant la fenêtre tolérée. Un geste difficile a donc une bande plus mince, et cela se voit avant
/// d'essayer.
/// </para>
/// <para>
/// Ce n'est qu'un affichage : le contrôleur de combat mesure le temps, note l'appui et donne ici le temps écoulé
/// (<see cref="Elapsed"/>) et le résultat (<see cref="ShowResult"/>).
/// </para>
/// </remarks>
public partial class ReactionRing : Control
{
    private const float TargetRadius = 84f;
    private const float StartRadius = 240f;

    /// <summary>Durée de l'éclat doré quand l'anneau se met à bouger.</summary>
    private const double FlareSeconds = 0.42;

    /// <summary>Hauteur du bandeau d'annonce, et sa distance à l'anneau grand ouvert.</summary>
    private const float BandHeight = 118f;
    private const float BandGap = 14f;

    /// <summary>L'annonce d'un geste : elle occupe l'écran un court instant, avant que l'anneau ne bouge.</summary>
    /// <param name="Title">Le mot qu'on lit du coin de l'œil (« EN GARDE ! »).</param>
    /// <param name="Detail">Qui frappe, et avec quoi.</param>
    /// <param name="Tint">Rouge pour se défendre, or pour attaquer.</param>
    /// <param name="From">D'où vient le coup, à l'écran (<c>null</c> : de soi).</param>
    public sealed record Herald(string Title, string Detail, Color Tint, Vector2? From);

    private static readonly Color Gold = Inks.Gold;
    private static readonly Color Bright = new(1f, 0.95f, 0.78f);

    private readonly List<(Vector2 Way, float Speed, float Size)> _sparks = new();
    private readonly RandomNumberGenerator _random = new();
    private Label _key = null!;
    private Label _hint = null!;
    private Label _dodgeHint = null!;
    private Label _result = null!;
    private Label _title = null!;
    private Label _detail = null!;
    private Label _expertise = null!;
    private Herald? _herald;
    private double _heraldSeconds;
    private double _elapsed;
    private double _lead = 1;
    private double _window;
    private double _perfect;
    private double _dodge;
    private double _verdictAt = -1;
    private Color _verdictColor;
    private Tween? _fade;

    /// <summary>Secondes depuis que l'anneau bouge (négatif : l'annonce dure encore) ; l'impact est à la fin du resserrement.</summary>
    public double Elapsed
    {
        get => _elapsed;
        set
        {
            _elapsed = value;
            _heraldSeconds = Math.Max(_heraldSeconds, -value);
            PlaceHerald();
            QueueRedraw();
        }
    }

    /// <summary>Pixels parcourus par l'anneau en une seconde.</summary>
    private float Speed => (float)((StartRadius - TargetRadius) / _lead);

    private bool InBand => Math.Abs(_elapsed - _lead) <= _window;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        Visible = false;
        _key = Text(22, new Vector2(-70f, -20f), new Vector2(140f, 40f));
        _key.VerticalAlignment = VerticalAlignment.Center;
        _hint = Text(20, new Vector2(-260f, TargetRadius + 58f), new Vector2(520f, 30f));
        _dodgeHint = Text(18, new Vector2(-320f, TargetRadius + 88f), new Vector2(640f, 28f));
        _expertise = Text(16, new Vector2(-320f, TargetRadius + 118f), new Vector2(640f, 24f));
        _title = Text(58, new Vector2(-600f, 0f), new Vector2(1200f, 74f));
        _detail = Text(20, new Vector2(-600f, 0f), new Vector2(1200f, 30f));
        _result = Text(36, new Vector2(-260f, -TargetRadius - 108f), new Vector2(520f, 50f));
    }

    private Label Text(int size, Vector2 at, Vector2 area)
    {
        var label = new Label { HorizontalAlignment = HorizontalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore, Position = at, Size = area };
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeConstantOverride("outline_size", 10);
        label.AddThemeColorOverride("font_outline_color", Inks.Outline);
        AddChild(label);
        return label;
    }

    /// <summary>Fait apparaître le geste, l'anneau grand ouvert, centré sur <see cref="Control.Position"/>.</summary>
    /// <param name="action">Ce qu'on fait en appuyant (« PARE », « ENCHAÎNE »).</param>
    /// <param name="lead">Secondes jusqu'à l'impact.</param>
    /// <param name="window">Écart toléré autour de l'impact.</param>
    /// <param name="perfect">Écart toléré pour un geste parfait.</param>
    /// <param name="dodge">Écart toléré pour esquiver (0 : on ne peut pas).</param>
    /// <param name="key">Touche à appuyer, si ce n'est pas celle de la parade.</param>
    /// <param name="herald">Ce qui prévient du geste.</param>
    /// <param name="expertise">Ce que l'expertise d'arme fait gagner (vide : rien).</param>
    public void Begin(string action, double lead, double window, double perfect, double dodge = 0, string? key = null, Herald? herald = null, string expertise = "")
    {
        _fade?.Kill();
        (_lead, _window, _perfect, _dodge) = (lead, window, perfect, dodge);
        _verdictAt = -1;
        (_herald, _heraldSeconds) = (herald, 0);
        _title.Text = herald?.Title ?? string.Empty;
        _detail.Text = herald?.Detail ?? string.Empty;
        _title.Tint(herald?.Tint.Lerp(Bright, 0.25f) ?? Bright);
        _detail.Tint(Bright);
        _title.Visible = _detail.Visible = herald is not null;
        _expertise.Text = expertise;
        _expertise.Tint(Inks.Faded);
        _expertise.Visible = expertise.Length > 0;
        _sparks.Clear();
        Modulate = Colors.White;
        Scale = Vector2.One;
        _key.Text = key ?? InputActions.KeyOf(InputActions.React);
        _key.Tint(Bright);
        _hint.Visible = action.Length > 0;
        _hint.Text = $"{action} QUAND L'ANNEAU ENTRE DANS LE CERCLE DORÉ";
        _hint.Tint(Gold);
        _dodgeHint.Text = $"{InputActions.KeyOf(InputActions.Dodge)} : ESQUIVE, ENTRE LES TRAITS BLEUS. RATÉE, ELLE FAIT PLUS MAL";
        _dodgeHint.Tint(Inks.Halo);
        _dodgeHint.Visible = dodge > 0;
        _key.Visible = true;
        _result.Visible = false;
        Elapsed = 0;
        Visible = true;
    }

    /// <summary>Affiche le verdict, puis s'efface.</summary>
    /// <param name="text">Le verdict.</param>
    /// <param name="color">Sa couleur.</param>
    /// <param name="sparks">0 : raté ; 1 : réussi ; 2 : parfait.</param>
    public void ShowResult(string text, Color color, int sparks = 0)
    {
        _key.Visible = _hint.Visible = _dodgeHint.Visible = _expertise.Visible = _title.Visible = _detail.Visible = false;
        _result.Text = text;
        _result.Tint(color);
        _result.Visible = true;
        _verdictAt = Now;
        _verdictColor = color;
        for (int i = 0; i < sparks * 22; i++)
        {
            _sparks.Add((Vector2.Right.Rotated(_random.RandfRange(0f, Mathf.Tau)), _random.RandfRange(120f, 230f + (sparks * 90f)), _random.RandfRange(3f, 6.5f)));
        }

        _fade?.Kill();
        Scale = Vector2.One * (sparks > 0 ? 1.3f : 1.08f);
        _fade = CreateTween();
        _fade.SetIgnoreTimeScale();
        _fade.TweenProperty(this, "scale", Vector2.One, 0.16).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        _fade.TweenInterval(0.5);
        _fade.TweenProperty(this, "modulate:a", 0f, 0.25);
        _fade.TweenCallback(Callable.From(() => Visible = false));
    }

    /// <summary>Part de l'annonce déjà passée (1 : l'anneau bouge).</summary>
    private float Heralded => _elapsed >= 0 || _heraldSeconds <= 0 ? 1f : 1f - (float)(-_elapsed / _heraldSeconds);

    /// <summary>Le bandeau reste à l'écran le temps qu'on le lise, puis s'efface quand l'anneau arrive.</summary>
    private float BandFade => _herald is null ? 0f : _elapsed < 0 ? Mathf.Min(1f, Heralded * 6f) : Mathf.Clamp(1f - (float)(_elapsed / 0.3), 0f, 1f);

    /// <summary>Au-dessus de l'anneau s'il y a la place, sinon dessous : jamais par-dessus.</summary>
    private float BandTop => Position.Y > StartRadius + BandGap + BandHeight ? -StartRadius - BandGap - BandHeight : StartRadius + BandGap;

    private void PlaceHerald()
    {
        if (_herald is null || _verdictAt >= 0)
        {
            return;
        }

        // Le mot entre en glissant, d'un coup sec.
        float slide = Mathf.Pow(1f - Mathf.Min(1f, Heralded * 5f), 2f) * 260f;
        _title.Position = new Vector2(-600f - slide, BandTop + 8f);
        _detail.Position = new Vector2(-600f + slide, BandTop + 80f);
        _title.Modulate = _detail.Modulate = new Color(Colors.White, BandFade);
        // La touche bat tant que l'annonce dure : c'est elle qu'il faut avoir sous le doigt.
        _key.PivotOffset = _key.Size / 2f;
        _key.Scale = Vector2.One * (_elapsed < 0 ? 1.25f + (0.25f * Mathf.Sin(Heralded * Mathf.Tau * 2f)) : 1f);
    }

    /// <summary>L'écran s'assombrit, un bandeau barre l'image, et un trait file de l'attaquant vers sa cible.</summary>
    private void DrawHerald(Herald herald)
    {
        float t = Heralded;
        Vector2 screen = GetViewportRect().Size;
        DrawRect(new Rect2(-Position, screen), new Color(0.01f, 0.015f, 0.05f, 0.42f * Mathf.Min(1f, t * 4f)));
        if (herald.From is { } from && _elapsed < 0)
        {
            Vector2 start = from - Position, way = -start.Normalized(), side = way.Orthogonal();
            float reach = start.Length() * Mathf.Min(1f, t * 1.6f);
            Vector2 tip = start + (way * reach);
            DrawColoredPolygon(new[] { start - (side * 3f), tip, start + (side * 3f), start - (way * 14f) }, new Color(herald.Tint, 0.85f));
            DrawArc(start, 26f + (70f * t), 0f, Mathf.Tau, 48, new Color(herald.Tint, 1f - t), 7f * (1f - t) + 1f, true);
        }

        float fade = BandFade;
        if (fade <= 0.02f)
        {
            return;
        }

        float open = Mathf.Min(1f, t * 7f), middle = BandTop + (BandHeight / 2f), half = BandHeight * 0.5f * open;
        var left = new Vector2(-Position.X, middle);
        DrawRect(new Rect2(left.X, middle - half, screen.X, half * 2f), new Color(0.02f, 0.03f, 0.08f, 0.88f * fade));
        DrawRect(new Rect2(left.X, middle - half, screen.X, 4f), new Color(herald.Tint, fade));
        DrawRect(new Rect2(left.X, middle + half - 4f, screen.X, 4f), new Color(herald.Tint, fade));
    }

    private static double Now => Time.GetTicksUsec() / 1_000_000.0;

    public override void _Process(double delta)
    {
        if (Visible && _verdictAt >= 0)
        {
            QueueRedraw();
        }
    }

    public override void _Draw()
    {
        if (_herald is { } herald && _verdictAt < 0)
        {
            DrawHerald(herald);
        }

        // Un disque sombre détache le tout du décor, quel qu'il soit.
        for (int i = 0; i < 6; i++)
        {
            DrawCircle(Vector2.Zero, TargetRadius + 78f - (i * 9f), new Color(0.015f, 0.025f, 0.06f, 0.10f));
        }

        float half = Mathf.Max(7f, (float)_window * Speed);
        float core = Mathf.Max(3f, (float)_perfect * Speed);
        bool playing = _verdictAt < 0;
        bool hot = playing && InBand;

        // La bande : assez large, on a le droit d'y être ; le cœur clair, c'est le geste parfait.
        DrawArc(Vector2.Zero, TargetRadius, 0f, Mathf.Tau, 72, new Color(Gold, hot ? 0.75f : 0.42f), half * 2f, true);
        DrawArc(Vector2.Zero, TargetRadius, 0f, Mathf.Tau, 72, new Color(Bright, hot ? 1f : 0.80f), core * 2f, true);
        DrawArc(Vector2.Zero, TargetRadius - half, 0f, Mathf.Tau, 72, Gold, 2.5f, true);
        DrawArc(Vector2.Zero, TargetRadius + half, 0f, Mathf.Tau, 72, Gold, 2.5f, true);

        // L'esquive : deux traits bleus, plus serrés que la bande.
        if (_dodge > 0)
        {
            float slip = (float)_dodge * Speed;
            DrawArc(Vector2.Zero, TargetRadius - slip, 0f, Mathf.Tau, 72, Inks.Awakening, 3f, true);
            DrawArc(Vector2.Zero, TargetRadius + slip, 0f, Mathf.Tau, 72, Inks.Awakening, 3f, true);
        }

        if (playing)
        {
            if (_elapsed >= 0)
            {
                DrawFlare();
            }

            // Pendant l'annonce, l'anneau attend, grand ouvert.
            float radius = Mathf.Max(6f, StartRadius - (Speed * (float)Math.Max(0, _elapsed)));
            // Bleu sur or : il se détache toujours de la bande.
            Color ring = hot ? Inks.Awakening : Inks.Halo;
            DrawArc(Vector2.Zero, radius, 0f, Mathf.Tau, 96, new Color(ring, 0.30f), 20f, true);
            DrawArc(Vector2.Zero, radius, 0f, Mathf.Tau, 96, new Color(0.02f, 0.03f, 0.07f, 0.9f), 14f, true);
            DrawArc(Vector2.Zero, radius, 0f, Mathf.Tau, 96, ring, hot ? 8.5f : 7f, true);
            return;
        }

        DrawVerdict((float)(Now - _verdictAt));
    }

    /// <summary>L'éclat doré du début : des rayons qui jaillissent, pour qu'on sache qu'une action bonus arrive.</summary>
    private void DrawFlare()
    {
        float t = (float)(_elapsed / FlareSeconds);
        // Au tout dernier instant, les rayons n'ont plus d'épaisseur : rien à dessiner.
        if (t >= 0.98f)
        {
            return;
        }

        float fade = (1f - t) * (1f - t);
        for (int i = 0; i < 12; i++)
        {
            Vector2 way = Vector2.Right.Rotated((Mathf.Tau * i / 12f) + 0.13f);
            float from = TargetRadius + 24f + (90f * t), length = (i % 2 == 0 ? 120f : 70f) * (1f - (t * 0.5f));
            Vector2 side = way.Orthogonal() * (i % 2 == 0 ? 7f : 4f) * (1f - t);
            DrawColoredPolygon(new[] { (way * from) - side, way * (from + length), (way * from) + side }, new Color(i % 2 == 0 ? Bright : Gold, fade));
        }

        DrawCircle(Vector2.Zero, TargetRadius * (0.5f + t), new Color(Gold, 0.45f * fade));
    }

    /// <summary>Le verdict : une onde, et des étincelles quand c'est réussi.</summary>
    private void DrawVerdict(float t)
    {
        float fade = Mathf.Clamp(1f - (t / 0.6f), 0f, 1f);
        if (fade <= 0.03f)
        {
            return;
        }

        DrawArc(Vector2.Zero, TargetRadius + (150f * Mathf.Sqrt(t)), 0f, Mathf.Tau, 72, new Color(_verdictColor, fade * (_sparks.Count > 0 ? 0.9f : 0.35f)), 9f * fade, true);
        foreach ((Vector2 way, float speed, float size) in _sparks)
        {
            Vector2 at = way * (TargetRadius + (speed * Mathf.Sqrt(t)));
            Vector2 long_ = way * size * 2.6f * fade, wide = way.Orthogonal() * size * 0.6f * fade;
            DrawColoredPolygon(new[] { at - long_, at + wide, at + long_, at - wide }, new Color(Bright.Lerp(_verdictColor, 0.5f), fade));
        }
    }
}
