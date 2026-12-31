using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Godot;
using Isekai.Core;

namespace Isekai.Presentation.UI;

/// <summary>
/// La voix de Hilda à l'écran : son visage, une phrase courte, et au besoin une flèche posée sur ce qu'il faut toucher.
/// Elle ne prend jamais la souris et ne met rien en pause.
/// </summary>
public partial class LessonGuide : Control
{
    private const float Wide = 480f;
    private const float Face = 40f;
    private const float Pad = 18f;
    private const int TextSize = 21;
    private const float Line = 31f;

    private static readonly Regex Pieces = new(@"\[[^\]]+\][.,]?|\S+", RegexOptions.Compiled);

    private readonly Queue<string> _waiting = new();
    private string _text = string.Empty;
    private Vector2? _tip;
    private Rect2? _frame;
    private double _left = double.MaxValue;
    private double _time;

    public LessonGuide()
    {
        SetAnchorsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
    }

    /// <summary>En bas à gauche, discret ; sinon sous le cadre du héros, pour le combat guidé : au milieu, il cacherait les combattants.</summary>
    public bool Low { get; init; }

    /// <summary>Qui parle.</summary>
    public Texture2D? Portrait { get; set; }

    public string Text => _text;

    /// <summary>La flèche est posée sur quelque chose.</summary>
    public bool Points => _tip is not null;

    /// <summary>Dit ceci, et montre cela (un point, ou un bouton entier).</summary>
    public void Say(string text, Vector2? tip = null, Rect2? frame = null)
    {
        (_text, _tip, _frame, _left) = (text, frame is { } box ? new Vector2(box.GetCenter().X, box.Position.Y) : tip, frame, double.MaxValue);
        QueueRedraw();
    }

    /// <summary>Le dira pendant quelques secondes, chacun son tour.</summary>
    public void Mention(string text) => _waiting.Enqueue(text);

    public void Hush() => Say(string.Empty);

    public override void _Process(double delta)
    {
        if (!Visible)
        {
            return;
        }

        _time += delta / Math.Max(0.05, Engine.TimeScale);
        _left -= delta / Math.Max(0.05, Engine.TimeScale);
        if (_left <= 0)
        {
            Hush();
        }

        if (_text.Length == 0 && _waiting.TryDequeue(out string? next))
        {
            Say(next);
            // Le temps de lire, sans se presser.
            _left = 5 + (next.Length * 0.06);
        }

        if (_text.Length > 0)
        {
            QueueRedraw();
        }
    }

    public override void _Draw()
    {
        if (_text.Length == 0)
        {
            return;
        }

        float room = Wide - (Face * 2f) - (Pad * 3f);
        List<List<string>> lines = Wrap(GameTranslation.Say(_text), room);
        float tall = Mathf.Max((Face * 2f) + 16f, (lines.Count * Line) + (Pad * 1.4f));
        Vector2 at = Low ? new Vector2(34f, Size.Y - tall - 96f) : new Vector2(34f, 270f);
        float alpha = (float)Mathf.Clamp(_left / 0.6, 0, 1);
        var plate = new Rect2(at, Wide, tall);
        DrawRect(plate, new Color(0.03f, 0.06f, 0.13f, 0.93f * alpha));
        DrawRect(plate, Inks.Awakening with { A = 0.75f * alpha }, false, 2f);
        Vector2 face = at + new Vector2(Pad + Face, tall / 2f);
        if (Portrait is { } portrait)
        {
            FoeMarks.DrawPortrait(this, portrait, face, Face, alpha);
            DrawArc(face, Face, 0f, Mathf.Tau, 48, Inks.Gold with { A = alpha }, 2.5f, true);
        }

        float y = at.Y + ((tall - (lines.Count * Line)) / 2f) + (Line * 0.72f);
        foreach (List<string> line in lines)
        {
            float x = at.X + (Pad * 2f) + (Face * 2f);
            foreach (string word in line)
            {
                if (IsKey(word))
                {
                    float half = KeyHalf(word);
                    KeyBadge.DrawKey(this, new Vector2(x + half, y - 7f), 14f, word[1..word.IndexOf(']', StringComparison.Ordinal)], Inks.Halo with { A = 0.8f * alpha }, 17);
                    x += half * 2f;
                    string rest = word[(word.IndexOf(']', StringComparison.Ordinal) + 1)..];
                    if (rest.Length > 0)
                    {
                        x += Put(rest, new Vector2(x + 2f, y), alpha);
                    }
                }
                else
                {
                    x += Put(word, new Vector2(x, y), alpha);
                }

                x += 7f;
            }

            y += Line;
        }

        DrawArrow();
    }

    private void DrawArrow()
    {
        if (_frame is { } frame)
        {
            float beat = 0.55f + (0.45f * Mathf.Sin((float)_time * 5f));
            DrawRect(frame.Grow(5f + (beat * 3f)), Inks.Gold with { A = 0.5f + (0.5f * beat) }, false, 3f);
        }

        if (_tip is not { } tip)
        {
            return;
        }

        Vector2 point = tip + new Vector2(0f, -14f - (Mathf.Abs(Mathf.Sin((float)_time * 4f)) * 16f));
        Vector2[] shape = { new(0f, 0f), new(-26f, -28f), new(-10f, -28f), new(-10f, -58f), new(10f, -58f), new(10f, -28f), new(26f, -28f) };
        Vector2[] arrow = shape.Select(p => p + point).ToArray();
        DrawColoredPolygon(arrow, Inks.Gold);
        DrawPolyline(arrow.Append(arrow[0]).ToArray(), Inks.Outline, 4f, true);
    }

    private float Put(string word, Vector2 at, float alpha)
    {
        Font font = GetThemeDefaultFont();
        DrawString(font, at, word, HorizontalAlignment.Left, -1f, TextSize, Inks.Text with { A = alpha });
        return font.GetStringSize(word, HorizontalAlignment.Left, -1f, TextSize).X;
    }

    private static bool IsKey(string word) => word.Length > 2 && word[0] == '[' && word.Contains(']');

    private float KeyHalf(string word)
    {
        string key = GameTranslation.Say(word[1..word.IndexOf(']', StringComparison.Ordinal)]);
        int size = key.Length > 2 ? 12 : 17;
        return Mathf.Max(14f * 0.866f, (GetThemeDefaultFont().GetStringSize(key, HorizontalAlignment.Left, -1f, size).X / 2f) + 5.6f);
    }

    private float WidthOf(string word)
        => IsKey(word) ? (KeyHalf(word) * 2f) + 14f : GetThemeDefaultFont().GetStringSize(word, HorizontalAlignment.Left, -1f, TextSize).X;

    private List<List<string>> Wrap(string text, float room)
    {
        var lines = new List<List<string>> { new() };
        float x = 0f;
        foreach (string word in Pieces.Matches(text).Select(m => m.Value))
        {
            float wide = WidthOf(word) + 7f;
            if (x + wide > room && lines[^1].Count > 0)
            {
                lines.Add(new List<string>());
                x = 0f;
            }

            lines[^1].Add(word);
            x += wide;
        }

        return lines;
    }
}
