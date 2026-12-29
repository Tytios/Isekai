using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Isekai.Presentation.UI;

/// <summary>Une quête suivie, réduite à l'essentiel.</summary>
/// <param name="Id">Identifiant.</param>
/// <param name="Goal">Ce qu'il faut, ou où aller une fois remplie.</param>
/// <param name="Done">Fait.</param>
/// <param name="Count">À faire.</param>
/// <param name="Ready">Remplie.</param>
public sealed record QuestLine(string Id, string Goal, int Done, int Count, bool Ready)
{
    /// <summary>Clause facultative, en trois mots (vide : aucune).</summary>
    public string Clause { get; init; } = string.Empty;

    /// <summary>Elle est tenue.</summary>
    public bool ClauseKept { get; init; }
}

/// <summary>
/// Les quêtes suivies, sous le cadre du héros : un fil bleu, le but en quelques mots, et de petits hexagones qui se
/// remplissent. Elles pâlissent au bout de quelques secondes, sans jamais disparaître (demandé le 29/12/2026), et
/// reprennent leur éclat dès que l'une avance, en fermant le carnet (J), qui choisit lesquelles suivre, ou en passant une porte. La boussole, elle, garde toujours la direction.
/// </summary>
public partial class QuestPanel : Control
{
    /// <summary>Au-delà, des hexagones ne se comptent plus d'un coup d'œil : on écrit le nombre.</summary>
    private const int MostMarks = 6;
    private const float Row = 30f;
    private const float FadeSeconds = 0.8f;

    /// <summary>Ce qu'il en reste une fois pâlies.</summary>
    private const float Rest = 0.62f;

    /// <summary>Temps (s) où les lignes restent entières.</summary>
    private const float StaySeconds = 7f;

    /// <summary>Durée (s) de l'éclat quand une quête avance.</summary>
    private const float FlashSeconds = 1.6f;

    private readonly Dictionary<string, float> _flash = new();
    private IReadOnlyList<QuestLine> _lines = Array.Empty<QuestLine>();
    private float _left = StaySeconds;

    public IReadOnlyList<QuestLine> Lines => _lines;

    /// <summary>Le débutant garde ses quêtes sous les yeux.</summary>
    public bool Stays { get; set; }

    public override void _Ready() => MouseFilter = MouseFilterEnum.Ignore;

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
        Recall();
    }

    /// <summary>Les lignes reviennent un moment.</summary>
    public void Recall()
    {
        _left = StaySeconds;
        QueueRedraw();
    }

    public override void _Process(double delta)
    {
        // Le temps ne passe que si on les voit : une fenêtre ouverte ne les use pas.
        if (!IsVisibleInTree())
        {
            return;
        }

        _left = Stays ? Mathf.Max(_left, FadeSeconds) : Mathf.Max(0f, _left - (float)delta);
        Modulate = new Color(1f, 1f, 1f, Mathf.Lerp(Rest, 1f, Mathf.Clamp(_left / FadeSeconds, 0f, 1f)));
        if (_flash.Count == 0)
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
        ObjectiveLine.DrawThread(this, y, Row, 0.8f);
        float middle = y + (Row / 2f);
        float x = 14f + KeyBadge.Write(this, line.Goal, new Vector2(14f, middle + 6f), 19, line.Ready ? Inks.Good : Inks.Text) + 14f;
        if (!line.Ready && line.Count > MostMarks)
        {
            x += KeyBadge.Write(this, $"{line.Done} / {line.Count}", new Vector2(x - 4f, middle + 6f), 18, Inks.Gold) + 6f;
        }
        else if (!line.Ready && line.Count > 0)
        {
            DrawMarks(line, x, middle, flash);
            x += (line.Count * 16f) + 2f;
        }

        if (line.Clause.Length > 0)
        {
            // Facultative : plus petite, et dorée une fois tenue.
            KeyBadge.Write(this, line.Clause, new Vector2(x, middle + 5f), 16, line.ClauseKept ? Inks.Gold : Inks.Faded);
        }
    }

    private void DrawMarks(QuestLine line, float x, float middle, float flash)
    {
        for (int i = 0; i < line.Count; i++)
        {
            bool full = i < line.Done;
            float size = 6f + (full && i == line.Done - 1 ? flash * 4f : 0f);
            Vector2[] mark = KeyBadge.Hexagon(new Vector2(x + (i * 16f), middle), size, size * 0.866f);
            DrawColoredPolygon(mark, full ? Inks.Gold.Lerp(Colors.White, flash * 0.5f) : Inks.Outline with { A = 0.6f });
            if (!full)
            {
                DrawPolyline(mark.Append(mark[0]).ToArray(), Inks.Faded, 1.2f, true);
            }
        }
    }
}
