using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Isekai.Presentation.Town;

/// <summary>Le panneau des groupes, à côté du grand tableau : quatre papiers, changés chaque matin.</summary>
public partial class GroupBoardView : Node3D
{
    private readonly List<BoardPaper> _papers = new();

    /// <summary>Épingle les annonces du jour.</summary>
    public void Show(IReadOnlyList<PaperText> texts, PaperPress press)
    {
        if (_papers.Select(p => p.Text).SequenceEqual(texts))
        {
            return;
        }

        _papers.ForEach(p => p.QueueFree());
        _papers.Clear();
        for (int i = 0; i < texts.Count; i++)
        {
            BoardPaper paper = BoardPaper.Create(texts[i], press);
            AddChild(paper);
            float lean = Mathf.DegToRad((texts[i].Seed % 9) - 4f);
            paper.Position = new Vector3((i - ((texts.Count - 1) * 0.5f)) * 0.40f, 0.20f + ((texts[i].Seed % 3) * 0.02f), 0.02f);
            paper.Rotation = new Vector3(0f, 0f, lean);
            _papers.Add(paper);
        }
    }
}
