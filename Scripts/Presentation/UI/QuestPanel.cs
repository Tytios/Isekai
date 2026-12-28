using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;

namespace Isekai.Presentation.UI;

/// <summary>Une quête suivie, réduite à l'essentiel.</summary>
/// <param name="Id">Identifiant.</param>
/// <param name="Title">Son titre.</param>
/// <param name="Goal">Ce qu'il faut, ou où aller une fois remplie.</param>
/// <param name="Done">Fait.</param>
/// <param name="Count">À faire.</param>
/// <param name="Ready">Remplie.</param>
public sealed record QuestLine(string Id, string Title, string Goal, int Done, int Count, bool Ready);

/// <summary>
/// Les quêtes suivies, à droite de l'écran d'exploration : un losange, un titre, un but, un filet qui se remplit. Pas de
/// cadre : une ombre légère, pour rester lisible sans prendre la place du paysage. Le carnet (J) choisit lesquelles.
/// </summary>
public partial class QuestPanel : Control
{
    private const float Wide = 330f;
    private const float Row = 62f;
    private const float Edge = 26f;
    private const float Top = 92f;

    /// <summary>Durée (s) de l'éclat quand une quête avance.</summary>
    private const float FlashSeconds = 1.6f;

    private readonly Dictionary<string, float> _flash = new();
    private IReadOnlyList<QuestLine> _lines = Array.Empty<QuestLine>();

    public IReadOnlyList<QuestLine> Lines => _lines;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.TopRight);
        OffsetLeft = -Wide - Edge;
        OffsetRight = -Edge;
        OffsetTop = Top;
        OffsetBottom = Top + (Row * 3f);
    }

    public void Show(IReadOnlyList<QuestLine> lines)
    {
        if (lines.SequenceEqual(_lines))
        {
            return;
        }

        foreach (QuestLine line in lines.Where(l => _lines.Any(old => old.Id == l.Id && old.Done < l.Done)))
        {
            _flash[line.Id] = FlashSeconds;
        }

        _lines = lines;
        QueueRedraw();
    }

    public override void _Process(double delta)
    {
        if (_flash.Count == 0 || !IsVisibleInTree())
        {
            return;
        }

        foreach (string id in _flash.Keys.ToList())
        {
            _flash[id] -= (float)delta;
            if (_flash[id] <= 0f)
            {
                _flash.Remove(id);
            }
        }

        QueueRedraw();
    }

    public override void _Draw()
    {
        for (int i = 0; i < _lines.Count; i++)
        {
            DrawLine(_lines[i], i * Row);
        }
    }

    private void DrawLine(QuestLine line, float y)
    {
        float flash = Mathf.Clamp(_flash.GetValueOrDefault(line.Id) / FlashSeconds, 0f, 1f);
        Color accent = line.Ready ? Inks.Good : Inks.Gold;
        // L'ombre naît à gauche et s'appuie sur le bord de l'écran.
        Color shade = Inks.Outline with { A = 0.50f }, none = shade with { A = 0f };
        DrawPolygon(new Vector2[] { new(0f, y), new(Wide * 0.45f, y), new(Wide * 0.45f, y + Row - 6f), new(0f, y + Row - 6f) }, new[] { none, shade, shade, none });
        DrawRect(new Rect2(Wide * 0.45f, y, (Wide * 0.55f) + Edge, Row - 6f), shade);

        const float text = 30f;
        var mark = new Vector2(14f, y + 19f);
        float size = 6.5f + (flash * 3f);
        DrawColoredPolygon(new[] { mark + new Vector2(0f, -size), mark + new Vector2(size, 0f), mark + new Vector2(0f, size), mark + new Vector2(-size, 0f) }, accent);

        string count = line.Ready || line.Count <= 0 ? string.Empty : $"{line.Done} / {line.Count}";
        float room = Wide - text - 6f;
        Write(line.Title, new Vector2(text, y + 25f), 19, Inks.Text, room);
        float taken = count.Length == 0 ? 0f : GetThemeDefaultFont().GetStringSize(count, HorizontalAlignment.Left, -1f, 16).X + 12f;
        Write(line.Goal, new Vector2(text, y + 44f), 15, line.Ready ? Inks.Good : Inks.Faded, room - taken);
        if (count.Length > 0)
        {
            Write(count, new Vector2(Wide - taken + 6f, y + 44f), 16, Inks.Gold, taken + 6f);
            float full = room * Mathf.Clamp(line.Done / (float)line.Count, 0f, 1f);
            DrawRect(new Rect2(text, y + 50f, room, 2f), Inks.Faded with { A = 0.28f });
            DrawRect(new Rect2(text, y + 50f, full, 2f), accent.Lerp(Colors.White, flash * 0.6f));
        }
    }

    private void Write(string text, Vector2 at, int size, Color color, float room)
    {
        text = GameTranslation.Say(text);
        Font font = GetThemeDefaultFont();
        // Trop long : on coupe au mot, le carnet dit tout.
        while (text.Length > 4 && font.GetStringSize(text, HorizontalAlignment.Left, -1f, size).X > room)
        {
            int cut = text.TrimEnd('…').LastIndexOf(' ');
            text = (cut > 3 ? text[..cut].TrimEnd(',', ' ') : text[..^2]) + "…";
        }

        DrawStringOutline(font, at, text, HorizontalAlignment.Left, -1f, size, 5, Inks.Outline with { A = 0.9f });
        DrawString(font, at, text, HorizontalAlignment.Left, -1f, size, color);
    }
}
