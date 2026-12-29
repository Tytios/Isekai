using System.Linq;
using Godot;
using Isekai.Core;

namespace Isekai.Presentation.UI;

/// <summary>Ce que dit la touche posée sur ce qu'on vise.</summary>
/// <param name="Key">Touche (vide : rien à presser, il faut attendre).</param>
/// <param name="Word">Un seul mot ; vide quand le geste est connu.</param>
/// <param name="Detail">Un nom qu'on ne lit pas sur place : une bête et son niveau, un donjon.</param>
/// <param name="Color">Couleur du bord.</param>
/// <param name="DetailColor">Couleur du nom.</param>
/// <param name="Level">Remplissage du bord, de 0 à 1.</param>
/// <param name="Holds">La touche se garde appuyée : une lueur fait le tour du bord pour le montrer.</param>
public readonly record struct BadgeLook(string Key, string Word, string Detail, Color Color, Color DetailColor, float Level = 0f, bool Holds = false);

/// <summary>
/// La touche « interagir », dans un hexagone posé sur l'objet visé, avec un mot à côté. Il n'affiche que ce qu'on lui
/// donne ; le temps est compté par <see cref="Isekai.Simulation.Feel.HoldGauge"/>.
/// </summary>
public partial class KeyBadge : Control
{
    private const float Radius = 23f;

    /// <summary>Durée (s) d'un tour de la lueur qui dit « garde la touche ».</summary>
    private const float SweepSeconds = 1.6f;

    private BadgeLook _look;
    private float _sweep;
    private Tween? _pop;
    private Tween? _fade;

    public BadgeLook Look => _look;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        Visible = false;
    }

    /// <summary>
    /// Pose la touche sur ce point du monde. Elle s'écarte du héros : posée sur lui, elle cacherait son visage.
    /// </summary>
    public void PlaceOn(Camera3D camera, Vector3 point, Vector3 hero, BadgeLook look)
    {
        Rect2 screen = GetViewport().GetVisibleRect().GrowIndividual(-60f, -70f, -190f, -90f);
        if (camera.IsPositionBehind(point))
        {
            point = hero;
        }

        Vector2 at = camera.UnprojectPosition(point);
        if (!camera.IsPositionBehind(hero))
        {
            // La silhouette du héros à l'écran, des pieds à la tête.
            Vector2 feet = camera.UnprojectPosition(hero), head = camera.UnprojectPosition(hero + (Vector3.Up * 1.8f));
            float half = (Mathf.Abs(feet.Y - head.Y) * 0.22f) + Radius + 8f;
            if (at.Y > head.Y - Radius && at.Y < feet.Y + Radius && Mathf.Abs(at.X - feet.X) < half)
            {
                at.X = feet.X + half;
            }
        }

        Place(at.Clamp(screen.Position, screen.End), look);
    }

    public void Place(Vector2 at, BadgeLook look)
    {
        Position = at;
        if (!Visible)
        {
            Visible = true;
            _sweep = 0f;
            _fade?.Kill();
            Modulate = Colors.Transparent;
            _fade = CreateTween();
            _fade.TweenProperty(this, "modulate", Colors.White, 0.14);
        }

        if (look != _look)
        {
            _look = look;
            QueueRedraw();
        }
    }

    /// <summary>C'est fait : l'hexagone éclate, puis disparaît.</summary>
    public void Pop()
    {
        _pop?.Kill();
        Scale = Vector2.One * 1.35f;
        _pop = CreateTween();
        _pop.TweenProperty(this, "scale", Vector2.One, 0.16).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
    }

    public override void _Process(double delta)
    {
        if (Visible && _look.Holds && _look.Level <= 0f)
        {
            _sweep = Mathf.PosMod(_sweep + ((float)delta / SweepSeconds), 1f);
            QueueRedraw();
        }
    }

    public override void _Draw()
    {
        float half = DrawKey(this, Vector2.Zero, Radius, _look.Key.Length > 0 ? _look.Key : "…", _look.Color with { A = 0.6f }, 21);
        Vector2[] edge = Hexagon(Vector2.Zero, Radius, half);
        if (_look.Level > 0f)
        {
            Trace(edge, 0f, _look.Level, _look.Color with { A = 0.35f }, 8f);
            Trace(edge, 0f, _look.Level, _look.Color, 3.5f);
        }
        else if (_look.Holds)
        {
            Trace(edge, Mathf.Max(0f, _sweep - 0.22f), _sweep, _look.Color, 2.5f);
        }

        float x = half + 11f;
        bool both = _look.Word.Length > 0 && _look.Detail.Length > 0;
        if (_look.Word.Length > 0)
        {
            Write(this, _look.Word, new Vector2(x, both ? -2f : 7f), 21, Inks.Text);
        }

        if (_look.Detail.Length > 0)
        {
            Write(this, _look.Detail, new Vector2(x, both ? 17f : 6f), 17, _look.DetailColor);
        }
    }

    /// <summary>Une touche dans son hexagone, élargi pour les noms longs. Rend sa demi-largeur.</summary>
    public static float DrawKey(Control on, Vector2 center, float radius, string key, Color border, int size)
    {
        key = GameTranslation.Say(key);
        Font font = on.GetThemeDefaultFont();
        size = key.Length > 2 ? Mathf.RoundToInt(size * 0.72f) : size;
        float wide = font.GetStringSize(key, HorizontalAlignment.Left, -1f, size).X;
        float half = Mathf.Max(radius * 0.866f, (wide / 2f) + (radius * 0.4f));
        Vector2[] edge = Hexagon(center, radius, half);
        on.DrawColoredPolygon(edge, Inks.Outline with { A = 0.78f });
        on.DrawPolyline(edge.Append(edge[0]).ToArray(), border, 1.5f, true);
        on.DrawString(font, center + new Vector2(-wide / 2f, size * 0.36f), key, HorizontalAlignment.Left, -1f, size, Inks.Text);
        return half;
    }

    /// <summary>Un texte à l'encre claire, cerné juste assez pour se lire sur la neige.</summary>
    public static float Write(Control on, string text, Vector2 at, int size, Color color)
    {
        text = GameTranslation.Say(text);
        Font font = on.GetThemeDefaultFont();
        on.DrawStringOutline(font, at, text, HorizontalAlignment.Left, -1f, size, 5, Inks.Outline with { A = 0.75f * color.A });
        on.DrawString(font, at, text, HorizontalAlignment.Left, -1f, size, color);
        return font.GetStringSize(text, HorizontalAlignment.Left, -1f, size).X;
    }

    /// <summary>Pointe en haut, comme les cases du combat ; le premier sommet est en haut, dans le sens des aiguilles.</summary>
    public static Vector2[] Hexagon(Vector2 center, float radius, float half) => new[]
    {
        center + new Vector2(0f, -radius), center + new Vector2(half, -radius / 2f), center + new Vector2(half, radius / 2f),
        center + new Vector2(0f, radius), center + new Vector2(-half, radius / 2f), center + new Vector2(-half, -radius / 2f),
    };

    /// <summary>Repasse une partie du bord, entre deux fractions du tour.</summary>
    private void Trace(Vector2[] edge, float from, float to, Color color, float width)
    {
        const int steps = 48;
        Vector2 At(float share)
        {
            float place = Mathf.Clamp(share, 0f, 1f) * edge.Length;
            int side = Mathf.Min((int)place, edge.Length - 1);
            return edge[side].Lerp(edge[(side + 1) % edge.Length], place - side);
        }

        int count = Mathf.Max(2, Mathf.CeilToInt((to - from) * steps));
        DrawPolyline(Enumerable.Range(0, count + 1).Select(i => At(Mathf.Lerp(from, to, i / (float)count))).ToArray(), color, width, true);
    }
}
