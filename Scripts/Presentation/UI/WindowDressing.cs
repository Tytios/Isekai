using System.Collections.Generic;
using Godot;
using Isekai.Core;

namespace Isekai.Presentation.UI;

/// <summary>
/// Habille une fenêtre du jeu (charte graphique §4) : une page du carnet sur sa couverture de cuir, un
/// panneau de cuir cousu ou un billet punaisé ; coins de laiton, curseur d'encre, ouverture en douceur.
/// </summary>
/// <remarks>
/// S'ajoute à n'importe quelle fenêtre par <see cref="Dress"/> : les menus ne décrivent que leur
/// contenu. Le fond passe derrière le contenu, le cadre et le curseur devant ; aucun des deux ne
/// reçoit la souris.
/// </remarks>
public partial class WindowDressing : Control
{
    /// <summary>De quoi une fenêtre est faite.</summary>
    public enum Look
    {
        /// <summary>Page du carnet : les menus.</summary>
        Page,

        /// <summary>Cuir cousu : les panneaux de jeu.</summary>
        Leather,

        /// <summary>Billet punaisé : les avis.</summary>
        Note,
    }

    /// <summary>Place laissée autour de la fenêtre pour la couverture et l'ombre.</summary>
    private const float Bleed = 40f;

    private static readonly Color Brass = new(0.74f, 0.56f, 0.30f);
    private static readonly Color BrassShade = new(0.42f, 0.28f, 0.13f);

    private readonly PanelContainer _window;
    private readonly bool _cursor;
    private readonly Look _look;
    private ColorRect? _backdrop;
    private Rect2 _focus;
    private float _focusAlpha;
    private float _time;
    private float _open = 1f;
    private bool _wasVisible;
    private static int _sheets;
    private Tween? _opening;

    private WindowDressing(PanelContainer window, Look look)
    {
        _window = window;
        _look = look;
        _cursor = look == Look.Page;
        Name = "Dressing";
        MouseFilter = MouseFilterEnum.Ignore;
        ProcessMode = ProcessModeEnum.Always;
    }

    /// <summary>Habille une fenêtre, une fois son contenu en place.</summary>
    /// <param name="window">La fenêtre (variante « SystemWindow »).</param>
    /// <param name="look">Page (menus : avec un curseur autour du choix), cuir ou billet.</param>
    public static void Dress(PanelContainer window, Look look = Look.Page)
    {
        if (look != Look.Leather)
        {
            // Encre sur papier : tout ce que contient la fenêtre suit.
            window.Theme = GD.Load<Theme>("res://Assets/UI/notebook_theme.tres");
        }

        var dressing = new WindowDressing(window, look);
        dressing._backdrop = new ColorRect
        {
            Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://Assets/Shaders/notebook.gdshader") },
            MouseFilter = MouseFilterEnum.Ignore,
        };
        var paper = (ShaderMaterial)dressing._backdrop.Material;
        paper.SetShaderParameter("look", (int)look);
        paper.SetShaderParameter("bleed", Bleed);
        // Chaque fenêtre a sa feuille, avec ses taches à elle.
        paper.SetShaderParameter("seed", 1f + (_sheets++ % 23));
        // Un conteneur replace ses enfants : l'écrin garde le fond libre de déborder sur les marges.
        var behind = new Control { Name = "Backdrop", MouseFilter = MouseFilterEnum.Ignore };
        behind.AddChild(dressing._backdrop);
        window.AddChild(behind);
        window.MoveChild(behind, 0);
        window.AddChild(dressing);
    }

    public override void _Process(double delta)
    {
        bool visible = _window.IsVisibleInTree();
        if (visible && !_wasVisible)
        {
            PlayOpening();
        }

        _wasVisible = visible;
        if (!visible)
        {
            return;
        }

        _time += (float)delta;
        FollowFocus((float)delta);
        QueueRedraw();
    }

    /// <summary>La fenêtre monte en fondu, puis ses lignes se posent l'une après l'autre.</summary>
    private void PlayOpening()
    {
        _opening?.Kill();
        _focusAlpha = 0f;
        _open = 0f;
        _window.Modulate = Colors.White with { A = 0f };
        _opening = CreateTween().SetParallel();
        _opening.TweenProperty(_window, "modulate:a", 1f, 0.18);
        _opening.TweenMethod(Callable.From<float>(v => _open = v), 0f, 1f, 0.45).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        if (!_cursor)
        {
            return;
        }

        int rank = 0;
        foreach (Control row in Rows())
        {
            row.Modulate = row.Modulate with { A = 0f };
            _opening.TweenProperty(row, "modulate:a", 1f, 0.2).SetDelay(0.05 + 0.035 * System.Math.Min(rank++, 10));
        }
    }

    private IEnumerable<Control> Rows()
    {
        Node? content = _window.GetChildOrNull<Node>(1);
        foreach (Node child in content?.GetChildren() ?? new Godot.Collections.Array<Node>())
        {
            if (child is Control { Visible: true } row)
            {
                yield return row;
            }
        }
    }

    private void FollowFocus(float dt)
    {
        Control? owner = _cursor ? GetViewport().GuiGetFocusOwner() : null;
        bool shown = owner is not null && _window.IsAncestorOf(owner) && owner.IsVisibleInTree();
        _focusAlpha = Mathf.MoveToward(_focusAlpha, shown ? 1f : 0f, dt * 7f);
        if (!shown)
        {
            return;
        }

        var target = new Rect2(owner!.GlobalPosition - GlobalPosition, owner.Size);
        float follow = _focusAlpha < 0.15f ? 1f : 1f - Mathf.Exp(-22f * dt);
        _focus = new Rect2(_focus.Position.Lerp(target.Position, follow), _focus.Size.Lerp(target.Size, follow));
    }

    public override void _Draw()
    {
        // Rectangle de la fenêtre entière, dans notre repère (nous n'occupons que ses marges intérieures).
        var frame = new Rect2(_window.GlobalPosition - GlobalPosition, _window.Size);
        if (_backdrop is not null)
        {
            _backdrop.GlobalPosition = _window.GlobalPosition - (Vector2.One * Bleed);
            _backdrop.Size = _window.Size + (Vector2.One * Bleed * 2f);
            ((ShaderMaterial)_backdrop.Material).SetShaderParameter("size_px", _window.Size);
        }

        switch (_look)
        {
            case Look.Page:
                DrawCorners(frame.Grow(15f), 40f);
                break;
            case Look.Leather:
                DrawCorners(frame, 15f);
                break;
            default:
                DrawPin(frame.Position + new Vector2(frame.Size.X * 0.5f, 13f));
                break;
        }

        if (_focusAlpha > 0.01f)
        {
            DrawCursor();
        }
    }

    /// <summary>Coins de laiton rivetés, comme sur un vieux livre ; ils se posent à l'ouverture.</summary>
    private void DrawCorners(Rect2 frame, float size)
    {
        float arm = size * (0.6f + (0.4f * _open));
        foreach (Vector2 corner in new[] { Vector2.Zero, Vector2.Right, Vector2.Down, Vector2.One })
        {
            Vector2 at = frame.Position + (frame.Size * corner);
            var x = new Vector2(corner.X > 0f ? -1f : 1f, 0f);
            var y = new Vector2(0f, corner.Y > 0f ? -1f : 1f);
            Vector2 bevel = (x + y) * 2.5f;
            DrawColoredPolygon(new[] { at + (x * 3f), at + (x * arm), at + ((x + y) * arm * 0.44f), at + (y * arm), at + (y * 3f) }, BrassShade);
            DrawColoredPolygon(new[] { at + bevel, at + (x * (arm - 5f)) + (y * 2f), at + ((x + y) * arm * 0.39f), at + (y * (arm - 5f)) + (x * 2f) }, Brass);
            Vector2 rivet = at + ((x + y) * arm * 0.22f);
            DrawCircle(rivet, arm * 0.075f, BrassShade);
            DrawCircle(rivet - new Vector2(0.6f, 0.9f), arm * 0.045f, Brass.Lightened(0.45f));
        }
    }

    /// <summary>Punaise d'un billet.</summary>
    private void DrawPin(Vector2 at)
    {
        DrawCircle(at + new Vector2(2f, 4f), 7f, new Color(0.05f, 0.02f, 0f, 0.35f));
        DrawCircle(at, 7f, new Color(0.45f, 0.07f, 0.05f));
        DrawCircle(at - new Vector2(1f, 1.4f), 5f, new Color(0.68f, 0.14f, 0.10f));
        DrawCircle(at - new Vector2(2f, 2.8f), 1.8f, new Color(0.95f, 0.62f, 0.52f));
    }

    /// <summary>Deux pointes d'encre qui battent de part et d'autre du choix.</summary>
    private void DrawCursor()
    {
        float beat = 3f + 2.5f * Mathf.Sin(_time * 5f);
        Color color = Inks.PageBad with { A = _focusAlpha };
        Rect2 box = _focus.Grow(4f);
        float middle = box.GetCenter().Y;
        foreach (float side in new[] { -1f, 1f })
        {
            float x = side < 0f ? box.Position.X - beat : box.End.X + beat;
            var tip = new Vector2(x - (side * 2f), middle);
            DrawColoredPolygon(new[] { tip, tip + new Vector2(side * 11f, -7f), tip + new Vector2(side * 7f, 0f), tip + new Vector2(side * 11f, 7f) }, color);
        }
    }
}

/// <summary>Bandeau d'une fenêtre : une illustration au lavis, un grand titre et son filet.</summary>
public partial class MenuBanner : Control
{
    private readonly TextureRect _art;
    private readonly Label _title;

    /// <param name="art">Illustration (nom du fichier dans Assets/Textures/Menus, sans extension).</param>
    /// <param name="title">Titre.</param>
    /// <param name="height">Hauteur occupée dans la fenêtre.</param>
    /// <param name="focus">Partie de l'image à montrer (0 : haut, 1 : bas).</param>
    public MenuBanner(string art, string title, float height = 118f, float focus = 0.5f)
    {
        CustomMinimumSize = new Vector2(0, height);
        MouseFilter = MouseFilterEnum.Ignore;
        _art = new TextureRect
        {
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            MouseFilter = MouseFilterEnum.Ignore,
            Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://Assets/Shaders/menu_banner.gdshader") },
        };
        AddChild(_art);
        _title = new Label { ThemeTypeVariation = "WindowTitle", HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis };
        _title.SetAnchorsPreset(LayoutPreset.FullRect);
        _title.OffsetBottom = -8f;
        AddChild(_title);
        Title = title;
        Show(art, focus);
    }

    public string Title
    {
        get => _title.Text;
        set => _title.Text = value.ToUpperInvariant();
    }

    /// <summary>Change l'illustration (« banner_bag », « banner_village »…).</summary>
    public void Show(string art, float focus = 0.5f)
    {
        _art.Texture = GD.Load<Texture2D>($"res://Assets/Textures/Menus/{art}.png");
        ((ShaderMaterial)_art.Material).SetShaderParameter("focus", focus);
    }

    public override void _Notification(int what)
    {
        if (what == NotificationResized && _art is not null)
        {
            // L'image déborde sur les marges de la fenêtre pour en toucher les bords.
            StyleBox? box = GetThemeStylebox("panel", "SystemWindow");
            float side = box?.GetMargin(Side.Left) ?? 0f;
            float top = box?.GetMargin(Side.Top) ?? 0f;
            _art.Position = new Vector2(-side, -top);
            _art.Size = new Vector2(Size.X + (side * 2f), Size.Y + top);
            ((ShaderMaterial)_art.Material).SetShaderParameter("size_px", _art.Size);
        }
    }

    public override void _Draw()
    {
        // Filet qui s'efface vers les bords, losange au centre.
        float y = Size.Y - 5f;
        float middle = Size.X * 0.5f;
        Color bright = _title.GetThemeColor("font_color") with { A = 0.7f };
        Color clear = bright with { A = 0f };
        foreach (float side in new[] { -1f, 1f })
        {
            DrawPolylineColors(new[] { new Vector2(middle + (side * 12f), y), new Vector2(middle + (side * Size.X * 0.42f), y) }, new[] { bright, clear }, 1.5f, true);
        }

        DrawColoredPolygon(new[] { new Vector2(middle, y - 6f), new Vector2(middle + 6f, y), new Vector2(middle, y + 6f), new Vector2(middle - 6f, y) }, bright);
    }
}

/// <summary>Titre d'une partie de fenêtre : losange, petites majuscules et filet qui s'efface.</summary>
public partial class SectionTitle : Label
{
    public SectionTitle(string text)
    {
        Text = text;
        ThemeTypeVariation = "SectionLabel";
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        CustomMinimumSize = new Vector2(0, 30);
        VerticalAlignment = VerticalAlignment.Center;
    }

    public override void _Draw()
    {
        Color gold = GetThemeColor("font_color");
        float y = Size.Y * 0.5f;
        DrawColoredPolygon(new[] { new Vector2(8f, y - 5f), new Vector2(13f, y), new Vector2(8f, y + 5f), new Vector2(3f, y) }, gold);
        float start = GetThemeFont("font").GetStringSize(Text, fontSize: GetThemeFontSize("font_size")).X + 38f;
        if (start < Size.X - 20f)
        {
            DrawPolylineColors(new[] { new Vector2(start, y), new Vector2(Size.X, y) }, new[] { gold with { A = 0.55f }, gold with { A = 0f } }, 1f, true);
        }
    }
}
