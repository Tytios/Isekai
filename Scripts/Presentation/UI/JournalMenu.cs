using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using Isekai.Core;
using Isekai.Presentation.Town;
using Isekai.Simulation.Town;

namespace Isekai.Presentation.UI;

/// <summary>Une quête en cours, telle que le carnet la montre.</summary>
/// <param name="Id">Identifiant de la quête.</param>
/// <param name="Paper">Le papier arraché au tableau.</param>
/// <param name="Done">Fait.</param>
/// <param name="Count">À faire (le vrai compte, une fois le mensonge découvert).</param>
/// <param name="Ready">Remplie : à rendre à la guilde.</param>
/// <param name="Reveal">Ce qu'on a découvert, si l'auteur a menti.</param>
public sealed record JournalEntry(string Id, PaperText Paper, int Done, int Count, bool Ready, string Reveal);

/// <summary>
/// Carnet de quêtes (touche J) : les papiers arrachés au tableau, glissés entre les pages, avec leurs
/// taches et leurs annotations. L'avancée se compte en bâtons, comme on le ferait à la main.
/// </summary>
public partial class JournalMenu : CanvasLayer
{
    private static readonly Vector2 PaperSize = new(330f, 474f);

    private HBoxContainer _papers = null!;
    private Label _facts = null!;
    private Func<string, bool> _abandon = _ => false;
    private Func<IReadOnlyList<JournalEntry>> _read = () => Array.Empty<JournalEntry>();
    private PaperPress? _press;
    private string? _confirming;

    public event Action? Closed;

    public bool IsOpen => Visible;

    public override void _Ready()
    {
        Layer = 5;
        Visible = false;
        var dim = new ColorRect { Color = new Color(0.02f, 0.03f, 0.08f, 0.6f) };
        dim.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(dim);
        var center = new CenterContainer();
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(center);
        var window = new PanelContainer { ThemeTypeVariation = "SystemWindow", CustomMinimumSize = new Vector2(1240, 820) };
        center.AddChild(window);
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 8);
        window.AddChild(box);
        box.AddChild(new MenuBanner("banner_village", "CARNET DE QUÊTES", 84f, 0.6f));
        _facts = new Label { ThemeTypeVariation = "MutedLabel", HorizontalAlignment = HorizontalAlignment.Center };
        box.AddChild(_facts);
        _papers = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        _papers.AddThemeConstantOverride("separation", 46);
        box.AddChild(_papers);
        var close = new Button { Text = "FERMER", CustomMinimumSize = new Vector2(220, 0), SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter };
        close.Pressed += Close;
        box.AddChild(close);
        WindowDressing.Dress(window);
        AddChild(new MenuFocus(window));
    }

    public override void _UnhandledInput(InputEvent inputEvent)
    {
        if (Visible && (inputEvent.IsActionPressed(InputActions.Cancel) || inputEvent.IsActionPressed(InputActions.Journal)))
        {
            Close();
            GetViewport().SetInputAsHandled();
        }
    }

    /// <param name="press">Presse qui écrit les papiers (celle du tableau : mêmes écritures, mêmes images).</param>
    /// <param name="read">Quêtes en cours.</param>
    /// <param name="abandon">Renonce à une quête.</param>
    public void Open(PaperPress? press, Func<IReadOnlyList<JournalEntry>> read, Func<string, bool> abandon)
    {
        _press = press;
        _read = read;
        _abandon = abandon;
        _confirming = null;
        Build();
        Visible = true;
        Game.Instance.Audio.Play(Sfx.PaperTouch, 6f);
    }

    private void Close()
    {
        if (Visible)
        {
            Visible = false;
            ItemText.Clear(_papers);
            Game.Instance.Audio.PlayUi(UiSound.Cancel);
            Closed?.Invoke();
        }
    }

    private void Build()
    {
        ItemText.Clear(_papers);
        IReadOnlyList<JournalEntry> entries = _read();
        _facts.Text = entries.Count > 0
            ? "Les papiers arrachés au tableau. Une quête remplie se rend au comptoir de la guilde."
            : string.Empty;
        if (entries.Count == 0)
        {
            Label empty = ItemText.Muted("Rien entre ces pages, sinon des miettes.\nLe tableau du hall de la guilde ne demande qu'à être dégarni.", 640f);
            empty.HorizontalAlignment = HorizontalAlignment.Center;
            empty.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            empty.AddThemeFontSizeOverride("font_size", 24);
            _papers.AddChild(empty);
            return;
        }

        foreach (JournalEntry entry in entries)
        {
            _papers.AddChild(MakeColumn(entry));
        }
    }

    private VBoxContainer MakeColumn(JournalEntry entry)
    {
        var column = new VBoxContainer { CustomMinimumSize = new Vector2(PaperSize.X, 0) };
        column.AddThemeConstantOverride("separation", 4);
        column.AddChild(MakePaper(entry.Paper));
        column.AddChild(new TallyMarks(entry.Done, entry.Count, entry.Paper.Seed));
        string state = entry.Ready ? "REMPLIE : À RENDRE À LA GUILDE" : entry.Reveal.Length > 0 ? $"On t'a menti. {entry.Reveal}" : $"{entry.Done} sur {entry.Count}";
        Label label = ItemText.Muted(state, PaperSize.X).Tint(entry.Ready ? Inks.Good : entry.Reveal.Length > 0 ? Inks.Ember : Inks.Faded);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        column.AddChild(label);
        if (!entry.Ready)
        {
            // Deux clics : un papier abandonné repart au tableau, à la vue de tous.
            bool sure = _confirming == entry.Id;
            Button abandon = ItemText.Action(sure ? "VRAIMENT ?" : "ABANDONNER", () =>
            {
                if (!sure)
                {
                    _confirming = entry.Id;
                }
                else
                {
                    _confirming = null;
                    if (_abandon(entry.Id))
                    {
                        Game.Instance.Audio.Play(Sfx.PaperRip);
                    }
                }

                Build();
            });
            abandon.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
            column.AddChild(abandon);
        }

        return column;
    }

    /// <summary>La feuille elle-même : même usure et même encre qu'au tableau, un peu de travers.</summary>
    private Control MakePaper(PaperText text)
    {
        const float bleed = 14f;
        var place = new Control { CustomMinimumSize = PaperSize, MouseFilter = Control.MouseFilterEnum.Ignore };
        var material = new ShaderMaterial { Shader = GD.Load<Shader>("res://Assets/Shaders/notebook.gdshader") };
        material.SetShaderParameter("look", 2);
        // Écrit par des gens : ce papier-là n'a rien de magique.
        material.SetShaderParameter("awake", false);
        material.SetShaderParameter("bleed", bleed);
        material.SetShaderParameter("size_px", PaperSize);
        material.SetShaderParameter("sheet_scale", PaperSize.X / text.Size.X);
        material.SetShaderParameter("seed", (float)(text.Seed % 97));
        material.SetShaderParameter("sheet_wear", BoardPaper.WearOf(text));
        material.SetShaderParameter("dirt", text.Dirt);
        material.SetShaderParameter("blood", text.Blood * 0.45f);
        var sheet = new ColorRect
        {
            Material = material,
            Position = new Vector2(-bleed, -bleed),
            Size = PaperSize + (Vector2.One * bleed * 2f),
            Rotation = Mathf.DegToRad((text.Seed % 5) - 2f) * 0.8f,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        sheet.PivotOffset = sheet.Size * 0.5f;
        place.AddChild(sheet);
        _ = Print(material, text);
        return place;
    }

    private async Task Print(ShaderMaterial material, PaperText text)
    {
        if (_press is { } press && await press.Print(text) is { } ink && IsInstanceValid(material))
        {
            material.SetShaderParameter("ink", ink);
            material.SetShaderParameter("has_ink", true);
        }
    }
}

/// <summary>Bâtons tracés à la plume, par paquets de cinq ; ceux qui restent à faire sont en pointillé pâle.</summary>
public partial class TallyMarks : Control
{
    private const float Step = 13f;
    private const float Gap = 14f;

    private readonly int _done;
    private readonly int _count;
    private readonly int _seed;

    public TallyMarks(int done, int count, int seed)
    {
        (_done, _count, _seed) = (done, count, seed);
        CustomMinimumSize = new Vector2(0f, 34f);
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public TallyMarks()
    {
    }

    public override void _Draw()
    {
        // Le cinquième bâton barre les quatre autres : un paquet tient dans quatre pas.
        float width = 0f;
        for (int left = _count; left > 0; left -= 5)
        {
            width += (Math.Min(left, 4) * Step) + Gap;
        }

        float x = (Size.X - width + Gap) * 0.5f;
        for (int i = 0; i < _count; i++)
        {
            int inPack = i % 5;
            float lean = (((_seed + (i * 7)) % 5) - 2) * 0.9f;
            Color color = i < _done ? Inks.Halo : Inks.Faded with { A = 0.35f };
            float thickness = i < _done ? 3.2f : 2f;
            if (inPack == 4)
            {
                DrawLine(new Vector2(x - (Step * 4f) - 5f, 24f + lean), new Vector2(x - 2f, 10f - lean), color, thickness, true);
                x += Gap;
                continue;
            }

            DrawLine(new Vector2(x + lean, 5f + Math.Abs(lean)), new Vector2(x - lean + 1f, 29f - lean), color, thickness, true);
            x += Step;
        }
    }
}
