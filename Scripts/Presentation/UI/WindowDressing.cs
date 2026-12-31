using System.Collections.Generic;
using Godot;
using Isekai.Core;

namespace Isekai.Presentation.UI;

/// <summary>
/// Habille une fenêtre du jeu (charte graphique §4) : un parchemin éveillé, couleur de nuit, dont
/// la déchirure luit. Une lueur en fait le tour ; ferrures d'acier, curseur, ouverture en douceur.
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
        /// <summary>Feuille posée sur sa couverture de cuir : les menus.</summary>
        Page,

        /// <summary>Feuille seule : les panneaux de jeu.</summary>
        Panel,

        /// <summary>Feuille scellée d'un cristal : les avis.</summary>
        Note,
    }

    /// <summary>Place laissée autour de la fenêtre pour la couverture et l'ombre.</summary>
    private const float Bleed = 40f;

    private static readonly Color Steel = new(0.27f, 0.36f, 0.52f);
    private static readonly Color SteelShade = new(0.07f, 0.10f, 0.18f);

    private const float ScreenMargin = 24f;

    private readonly PanelContainer _window;
    private Vector2 _wished;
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
    /// <param name="look">Menu (avec un curseur autour du choix), panneau de jeu ou avis.</param>
    public static void Dress(PanelContainer window, Look look = Look.Page)
    {
        var dressing = new WindowDressing(window, look);
        dressing._backdrop = new ColorRect
        {
            Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://Assets/Shaders/notebook.gdshader") },
            MouseFilter = MouseFilterEnum.Ignore,
        };
        var paper = (ShaderMaterial)dressing._backdrop.Material;
        paper.SetShaderParameter("look", (int)look);
        paper.SetShaderParameter("bleed", Bleed);
        // Chaque fenêtre a sa feuille, avec son usure à elle.
        paper.SetShaderParameter("seed", 1f + (_sheets++ % 23));
        // Un conteneur replace ses enfants : l'écrin garde le fond libre de déborder sur les marges.
        var behind = new Control { Name = "Backdrop", MouseFilter = MouseFilterEnum.Ignore };
        behind.AddChild(dressing._backdrop);
        window.AddChild(behind);
        window.MoveChild(behind, 0);
        window.AddChild(dressing);
    }

    public override void _Ready()
    {
        _wished = _window.CustomMinimumSize;
        // Avec de grands textes, une fenêtre pensée pour l'écran entier n'y tient plus.
        GetViewport().SizeChanged += FitScreen;
        FitScreen();
        if (_window.GetParent() is CenterContainer center)
        {
            center.SortChildren += ShrinkToScreen;
        }
    }

    public override void _ExitTree() => GetViewport().SizeChanged -= FitScreen;

    /// <summary>D'abord, la fenêtre rend la place qu'elle avait en trop : ses listes défilent davantage.</summary>
    private void FitScreen()
    {
        Vector2 room = GetViewportRect().Size - (Vector2.One * ScreenMargin);
        _window.CustomMinimumSize = _wished.Min(room);
        (_window.GetParent() as Container)?.QueueSort();
    }

    /// <summary>Si son contenu dépasse encore, elle rapetisse juste assez (le conteneur vient de la placer).</summary>
    private void ShrinkToScreen()
    {
        Vector2 room = GetViewportRect().Size;
        float scale = Mathf.Min(1f, Mathf.Min(room.X / _window.Size.X, room.Y / _window.Size.Y));
        if (scale < 1f && _look == Look.Page)
        {
            _window.Scale = Vector2.One * scale;
            _window.Position = ((room - (_window.Size * scale)) * 0.5f).Max(Vector2.Zero);
        }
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

        Transform2D toHere = GetGlobalTransform().AffineInverse();
        var target = new Rect2(toHere * owner!.GlobalPosition, owner.Size);
        float follow = _focusAlpha < 0.15f ? 1f : 1f - Mathf.Exp(-22f * dt);
        _focus = new Rect2(_focus.Position.Lerp(target.Position, follow), _focus.Size.Lerp(target.Size, follow));
    }

    public override void _Draw()
    {
        // Rectangle de la fenêtre entière, dans notre repère (nous n'occupons que ses marges intérieures).
        var frame = new Rect2(-Position, _window.Size);
        if (_backdrop is not null)
        {
            _backdrop.Position = -_backdrop.GetParent<Control>().Position - (Vector2.One * Bleed);
            _backdrop.Size = _window.Size + (Vector2.One * Bleed * 2f);
            ((ShaderMaterial)_backdrop.Material).SetShaderParameter("size_px", _window.Size);
        }

        switch (_look)
        {
            case Look.Page:
                DrawCorners(frame.Grow(15f), 40f);
                break;
            case Look.Note:
                DrawCrystal(frame.Position + new Vector2(frame.Size.X * 0.5f, 15f), 11f);
                break;
        }

        if (_focusAlpha > 0.01f)
        {
            DrawCursor();
        }
    }

    /// <summary>Ferrures d'acier à cristal, comme sur un grimoire ; ils se posent à l'ouverture.</summary>
    private void DrawCorners(Rect2 frame, float size)
    {
        float arm = size * (0.6f + (0.4f * _open));
        foreach (Vector2 corner in new[] { Vector2.Zero, Vector2.Right, Vector2.Down, Vector2.One })
        {
            Vector2 at = frame.Position + (frame.Size * corner);
            var x = new Vector2(corner.X > 0f ? -1f : 1f, 0f);
            var y = new Vector2(0f, corner.Y > 0f ? -1f : 1f);
            Vector2 bevel = (x + y) * 2.5f;
            DrawColoredPolygon(new[] { at + (x * 3f), at + (x * arm), at + ((x + y) * arm * 0.44f), at + (y * arm), at + (y * 3f) }, SteelShade);
            DrawColoredPolygon(new[] { at + bevel, at + (x * (arm - 5f)) + (y * 2f), at + ((x + y) * arm * 0.39f), at + (y * (arm - 5f)) + (x * 2f) }, Steel);
            Vector2 rivet = at + ((x + y) * arm * 0.22f);
            DrawCrystal(rivet, arm * 0.13f);
        }
    }

    /// <summary>Petit cristal bleu à facettes, qui respire.</summary>
    private void DrawCrystal(Vector2 at, float size)
    {
        float beat = 0.75f + (0.25f * Mathf.Sin((_time * 1.8f) + (at.X * 0.01f)));
        DrawCircle(at, size * 1.9f, Inks.Awakening with { A = 0.16f * beat });
        DrawCircle(at, size * 1.35f, Inks.Awakening with { A = 0.22f * beat });
        Vector2 up = at + new Vector2(0f, -size), down = at + new Vector2(0f, size);
        Vector2 left = at + new Vector2(-size * 0.72f, 0f), right = at + new Vector2(size * 0.72f, 0f);
        DrawColoredPolygon(new[] { up, left, down }, new Color(0.62f, 0.88f, 1f).Darkened(0.25f * (1f - beat)));
        DrawColoredPolygon(new[] { up, down, right }, Inks.Awakening.Darkened(0.3f));
    }

    /// <summary>Deux pointes qui battent de part et d'autre du choix.</summary>
    private void DrawCursor()
    {
        float beat = 3f + 2.5f * Mathf.Sin(_time * 5f);
        Color color = Inks.Halo with { A = _focusAlpha };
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

/// <summary>Bandeau d'une fenêtre : une illustration fondue dans la feuille, un grand titre et son filet.</summary>
public partial class MenuBanner : Control
{
    /// <summary>Hauteur à montrer dans chaque vue du jeu (0 : haut, 1 : bas) : là où se passe quelque chose.</summary>
    private static readonly Dictionary<string, float> Sights = new()
    {
        ["banner_village"] = 0.30f, ["banner_camp"] = 0.40f, ["banner_choice"] = 0.40f, ["banner_craft"] = 0.42f, ["banner_deck"] = 0.46f, ["banner_equipment"] = 0.40f,
        ["banner_options"] = 0.55f, ["banner_pause"] = 0.30f, ["banner_trade"] = 0.24f, ["banner_training"] = 0.36f, ["banner_bag"] = 0.48f, ["menu_background"] = 0.30f,
    };

    private readonly TextureRect _art;
    private readonly Label _title;

    /// <param name="art">Illustration (nom du fichier dans Assets/Textures/Menus, sans extension).</param>
    /// <param name="title">Titre.</param>
    /// <param name="height">Hauteur occupée dans la fenêtre.</param>
    public MenuBanner(string art, string title, float height = 118f)
    {
        CustomMinimumSize = new Vector2(0, height);
        MouseFilter = MouseFilterEnum.Ignore;
        _art = new TextureRect
        {
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            MouseFilter = MouseFilterEnum.Ignore,
            Material = Paint(Vector2.One, new Vector2(1216f, 832f), 0.5f, 64f, 0.42f),
        };
        AddChild(_art);
        _title = new Label { ThemeTypeVariation = "WindowTitle", HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis };
        _title.SetAnchorsPreset(LayoutPreset.FullRect);
        _title.OffsetBottom = -8f;
        AddChild(_title);
        Title = title;
        Show(art);
    }

    /// <summary>Matière d'une illustration peinte sur la feuille (bandeaux et cartes).</summary>
    /// <param name="size">Taille affichée.</param>
    /// <param name="image">Taille de l'image.</param>
    /// <param name="focus">Partie de l'image à montrer (0 : haut, 1 : bas).</param>
    /// <param name="soft">Largeur du fondu des bords, en pixels.</param>
    /// <param name="foot">Hauteur où l'image s'efface vers le bas (1 : seulement au bord).</param>
    public static ShaderMaterial Paint(Vector2 size, Vector2 image, float focus, float soft, float foot)
    {
        var material = new ShaderMaterial { Shader = GD.Load<Shader>("res://Assets/Shaders/menu_banner.gdshader") };
        material.SetShaderParameter("size_px", size);
        material.SetShaderParameter("image_px", image);
        material.SetShaderParameter("focus", focus);
        material.SetShaderParameter("soft", soft);
        material.SetShaderParameter("foot", foot);
        return material;
    }

    public string Title
    {
        get => _title.Text;
        set => _title.Text = value.ToUpperInvariant();
    }

    /// <summary>Change l'illustration (« banner_bag », « banner_village »…).</summary>
    public void Show(string art)
    {
        _art.Texture = GD.Load<Texture2D>($"res://Assets/Textures/Menus/{art}.png");
        var paint = (ShaderMaterial)_art.Material;
        paint.SetShaderParameter("focus", Sights.GetValueOrDefault(art, 0.4f));
        paint.SetShaderParameter("image_px", _art.Texture.GetSize());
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
        float start = GetThemeFont("font").GetStringSize(GameTranslation.Say(Text), fontSize: GetThemeFontSize("font_size")).X + 38f;
        if (start < Size.X - 20f)
        {
            DrawPolylineColors(new[] { new Vector2(start, y), new Vector2(Size.X, y) }, new[] { gold with { A = 0.55f }, gold with { A = 0f } }, 1f, true);
        }
    }
}

/// <summary>
/// Fond d'une carte : un petit parchemin éveillé. Sa lueur dit l'état de la carte : faible au repos, vive au
/// survol, dorée quand elle est choisie, presque éteinte quand elle est indisponible.
/// </summary>
public partial class CardSheet : ColorRect
{
    private const float Bleed = 18f;

    private readonly Button _button = null!;
    private readonly ShaderMaterial _sheet = null!;
    private readonly Color _accent;
    private float _power = 0.75f;

    public CardSheet(Button button, string name, Color accent)
    {
        _button = button;
        _accent = accent;
        Name = "Sheet";
        MouseFilter = MouseFilterEnum.Ignore;
        _sheet = new ShaderMaterial { Shader = GD.Load<Shader>("res://Assets/Shaders/notebook.gdshader") };
        _sheet.SetShaderParameter("look", 2);
        _sheet.SetShaderParameter("bleed", Bleed);
        _sheet.SetShaderParameter("sheet_wear", 0.32f);
        _sheet.SetShaderParameter("sheet_scale", 1250f);
        // Une carte garde toujours la même feuille.
        int seed = 7;
        foreach (char c in name)
        {
            seed = ((seed * 31) + c) % 97;
        }

        _sheet.SetShaderParameter("seed", (float)seed);
        Material = _sheet;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        (OffsetLeft, OffsetTop, OffsetRight, OffsetBottom) = (-Bleed, -Bleed, Bleed, Bleed);
    }

    public CardSheet()
    {
    }

    public override void _Process(double delta)
    {
        (float power, Color accent) = _button.GetDrawMode() switch
        {
            BaseButton.DrawMode.Disabled => (0.2f, _accent),
            BaseButton.DrawMode.Hover => (1.7f, _accent),
            BaseButton.DrawMode.Pressed or BaseButton.DrawMode.HoverPressed => (1.7f, Inks.Gold),
            _ => (0.75f, _accent),
        };
        _power = Mathf.Lerp(_power, power, 1f - Mathf.Exp(-14f * (float)delta));
        _sheet.SetShaderParameter("power", _power);
        _sheet.SetShaderParameter("accent", accent);
        _sheet.SetShaderParameter("size_px", _button.Size);
    }
}
