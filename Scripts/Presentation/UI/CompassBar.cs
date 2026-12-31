using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Simulation.World;

namespace Isekai.Presentation.UI;

/// <summary>Un repère de la boussole.</summary>
/// <param name="At">Position au sol (x, z).</param>
/// <param name="Name">Nom, écrit quand on regarde vers lui.</param>
/// <param name="Kind">Ce que c'est (mêmes signes que la carte).</param>
/// <param name="IsGoal">Une quête, une épreuve ou une histoire y attend le héros.</param>
public sealed record CompassMark(Vector2 At, string Name, MapSign Kind, bool IsGoal);

/// <summary>
/// La rose des vents, déroulée en barre en haut de l'écran : on se repère d'un coup d'œil, sans déplier la carte.
/// Ce qui est au milieu est droit devant. Un repère hors du champ se range au bord, du côté où tourner.
/// </summary>
public partial class CompassBar : Control
{
    /// <summary>Largeur du champ montré, en degrés.</summary>
    private const float Field = 150f;

    private const float Widest = 460f;
    private const float Narrowest = 300f;
    private const float Line = 22f;

    /// <summary>En dessous de cet écart, on regarde vers le repère : son nom s'écrit.</summary>
    private const float Aim = 7f;

    private static readonly Color Night = new(0.02f, 0.04f, 0.10f);

    private readonly List<CompassMark> _marks = new();
    private Vector2 _hero;
    private float _heading;
    private float _cell = 1f;

    public CompassBar()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        Size = new Vector2(Widest, 58f);
        // Discrète : elle se lit quand on la cherche, et s'oublie le reste du temps.
        Modulate = new Color(1f, 1f, 1f, 0.72f);
    }

    /// <summary>Repères actuels, le plus proche du regard en dernier.</summary>
    public IReadOnlyList<CompassMark> Marks => _marks;

    public void SetMarks(IEnumerable<CompassMark> marks)
    {
        _marks.Clear();
        _marks.AddRange(marks);
        QueueRedraw();
    }

    /// <summary>Tourne la rose.</summary>
    /// <param name="heading">Cap du regard, en degrés.</param>
    /// <param name="hero">Position du héros au sol.</param>
    /// <param name="cell">Largeur d'une dalle, en mètres.</param>
    /// <param name="left">Bord droit du cadre du héros : la barre ne passe jamais dessous.</param>
    public void Turn(float heading, Vector2 hero, float cell, float left)
    {
        float screen = GetViewportRect().Size.X;
        float width = Mathf.Clamp(screen - (2f * (left + 24f)), Narrowest, Widest);
        Vector2 at = new(Mathf.Clamp((screen - width) / 2f, left + 16f, Mathf.Max(left + 16f, screen - width - 16f)), 10f);
        if (Mathf.Abs(heading - _heading) < 0.02f && hero.DistanceSquaredTo(_hero) < 0.01f && Size.X == width && Position == at)
        {
            return;
        }

        (_heading, _hero, _cell, Position, Size) = (heading, hero, cell, at, new Vector2(width, Size.Y));
        QueueRedraw();
    }

    public override void _Draw()
    {
        float half = Size.X / 2f;
        // Ni cadre ni fond : un simple fil, sur lequel se posent les repères.
        Band(new Rect2(0f, Line + 4f, Size.X, 1.2f), Inks.Halo with { A = 0.55f });

        // La rose : un trait tous les 15 degrés, une lettre tous les 45.
        for (int i = 0; i < 24; i++)
        {
            float turn = Compass.Turn(_heading, i * 15f);
            if (Mathf.Abs(turn) > Field / 2f)
            {
                continue;
            }

            float x = half + (turn / Field * Size.X);
            float fade = Fade(turn);
            if (i % 3 == 0)
            {
                bool cardinal = i % 6 == 0;
                Write(Compass.Winds[i / 3], new Vector2(x, 19f), cardinal ? 18 : 13, (i == 0 ? Inks.Gold : cardinal ? Inks.Text : Inks.Faded) with { A = fade });
            }
            else
            {
                DrawLine(new Vector2(x, Line), new Vector2(x, Line + 4f), Inks.Faded with { A = fade * 0.7f }, 1.2f, true);
            }
        }

        // Les repères, posés sous la rose : ceux qu'on cherche passent par-dessus les autres.
        CompassMark? aimed = null;
        float nearest = Aim;
        foreach (CompassMark mark in _marks.OrderBy(m => m.IsGoal).ThenByDescending(m => m.At.DistanceSquaredTo(_hero)))
        {
            float turn = TurnTo(mark);
            bool inside = Mathf.Abs(turn) <= (Field / 2f) - 6f;
            // Hors du champ, seuls les buts restent au bord : autrement, il y aurait foule.
            if (!inside && !mark.IsGoal)
            {
                continue;
            }

            float shown = Mathf.Clamp(turn, -(Field / 2f) + 6f, (Field / 2f) - 6f);
            Sign(mark, new Vector2(half + (shown / Field * Size.X), Line + 5f), inside ? 1f : 0.55f);
            if (Mathf.Abs(turn) < nearest || (mark.IsGoal && aimed is { IsGoal: false } && Mathf.Abs(turn) < Aim))
            {
                (aimed, nearest) = (mark, Mathf.Abs(turn));
            }
        }

        // Droit devant.
        DrawColoredPolygon(new[] { new Vector2(half - 4f, 0f), new Vector2(half + 4f, 0f), new Vector2(half, 5f) }, Inks.Halo);
        if (aimed is not null)
        {
            float away = aimed.At.DistanceTo(_hero);
            string text = away < _cell * 1.5f ? $"{aimed.Name} · tout près" : $"{aimed.Name} · {Mathf.RoundToInt(away / 5f) * 5} m";
            Write(text, new Vector2(half, 50f), 15, aimed.IsGoal ? Inks.Gold : Inks.Text);
        }
    }

    private float TurnTo(CompassMark mark)
    {
        Vector2 way = mark.At - _hero;
        return Compass.Turn(_heading, Compass.Bearing(way.X, way.Y));
    }

    /// <summary>Plein au centre, il s'efface vers les bords.</summary>
    private static float Fade(float turn) => Mathf.Clamp((1f - (Mathf.Abs(turn) / (Field / 2f))) * 3f, 0f, 1f);

    private void Band(Rect2 area, Color color)
    {
        Color none = color with { A = 0f };
        float edge = area.Size.X * 0.2f;
        (float l, float r, float t, float b) = (area.Position.X, area.End.X, area.Position.Y, area.End.Y);
        DrawPolygon(new Vector2[] { new(l, t), new(l + edge, t), new(l + edge, b), new(l, b) }, new[] { none, color, color, none });
        DrawRect(new Rect2(l + edge, t, area.Size.X - (2f * edge), b - t), color);
        DrawPolygon(new Vector2[] { new(r - edge, t), new(r, t), new(r, b), new(r - edge, b) }, new[] { color, none, none, color });
    }

    private void Write(string text, Vector2 at, int size, Color color)
    {
        text = GameTranslation.Say(text);
        Font font = GetThemeDefaultFont();
        at.X -= font.GetStringSize(text, HorizontalAlignment.Left, -1f, size).X / 2f;
        DrawStringOutline(font, at, text, HorizontalAlignment.Left, -1f, size, 5, Inks.Outline with { A = color.A });
        DrawString(font, at, text, HorizontalAlignment.Left, -1f, size, color);
    }

    private void Sign(CompassMark mark, Vector2 at, float alpha)
    {
        Color color = (mark.IsGoal ? Inks.Gold : mark.Kind == MapSign.Friend ? Inks.Good : Inks.Halo) with { A = alpha };
        Vector2[] shape = mark.IsGoal
            ? new Vector2[] { new(0f, -9f), new(8f, 0f), new(0f, 9f), new(-8f, 0f) }
            : mark.Kind switch
            {
                // Une tente, une tour crénelée, une porte, une maison ; un point pour les gens.
                MapSign.Camp => new Vector2[] { new(0f, -8f), new(9f, 7f), new(-9f, 7f) },
                // Un lit de côté : la tête, le matelas, les pieds.
                MapSign.Bed => new Vector2[] { new(-11f, -8f), new(-8f, -8f), new(-8f, -2f), new(11f, -2f), new(11f, 7f), new(8f, 7f), new(8f, 4f), new(-8f, 4f), new(-8f, 7f), new(-11f, 7f) },
                MapSign.City => new Vector2[] { new(-8f, -9f), new(-4f, -9f), new(-4f, -5f), new(4f, -5f), new(4f, -9f), new(8f, -9f), new(8f, 7f), new(-8f, 7f) },
                MapSign.Dungeon => new Vector2[] { new(-7f, 7f), new(-7f, -3f), new(-4f, -8f), new(4f, -8f), new(7f, -3f), new(7f, 7f) },
                MapSign.Friend => Enumerable.Range(0, 12).Select(i => Vector2.Right.Rotated(i / 12f * Mathf.Tau) * 6.5f).ToArray(),
                _ => new Vector2[] { new(0f, -9f), new(9f, -1f), new(6f, -1f), new(6f, 7f), new(-6f, 7f), new(-6f, -1f), new(-9f, -1f) },
            };
        shape = shape.Select(p => at + (p * 0.72f)).ToArray();
        DrawPolyline(shape.Append(shape[0]).ToArray(), Night with { A = alpha }, 3.5f, true);
        DrawColoredPolygon(shape, color);
    }
}
