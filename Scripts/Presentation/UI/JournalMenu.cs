using System;
using System.Collections.Generic;
using Godot;
using Isekai.Core;
using Isekai.Presentation.Town;

namespace Isekai.Presentation.UI;

/// <summary>Une quête en cours, telle que le carnet la montre.</summary>
/// <param name="Id">Identifiant de la quête.</param>
/// <param name="Paper">Le papier arraché au tableau.</param>
/// <param name="Done">Fait.</param>
/// <param name="Count">À faire (le vrai compte, une fois le mensonge découvert).</param>
/// <param name="Ready">Remplie : à rendre à la guilde.</param>
/// <param name="Unsigned">Arrachée, mais pas encore validée au comptoir.</param>
/// <param name="Reveal">Ce qu'on a découvert, si l'auteur a menti.</param>
public sealed record JournalEntry(string Id, PaperText Paper, int Done, int Count, bool Ready, bool Unsigned, string Reveal)
{
    /// <summary>Ce qu'on lit une fois la quête remplie : où la rendre.</summary>
    public string Return { get; init; } = "REMPLIE : À RENDRE AU COMPTOIR";
}

/// <summary>Pages du carnet.</summary>
public enum JournalPage
{
    Quests,
    Stories,
    Companies,
}

/// <summary>
/// Carnet de quêtes (touche J) : les papiers arrachés au tableau, glissés entre les pages, avec leurs
/// taches et leurs annotations. L'avancée se compte en bâtons, comme on le ferait à la main. Les autres pages
/// racontent ses histoires (<see cref="StoriesPage"/>) et les compagnies qui comptent (<see cref="CompaniesPage"/>).
/// </summary>
public partial class JournalMenu : CanvasLayer
{
    private static readonly Vector2 PaperSize = new(306f, 440f);

    private HBoxContainer _papers = null!;
    private CompaniesPage _companies = null!;
    private Button _questsTab = null!;
    private Button _companiesTab = null!;
    private Func<(IReadOnlyList<CompanyEntry> Entries, int Today)> _meet = () => (Array.Empty<CompanyEntry>(), 0);
    private StoriesPage _stories = null!;
    private Button _storiesTab = null!;
    private Func<IReadOnlyList<StoryEntry>> _tell = () => Array.Empty<StoryEntry>();
    private JournalPage _page;
    private Label _facts = null!;
    private Func<IReadOnlyList<JournalEntry>> _read = () => Array.Empty<JournalEntry>();
    private PaperPress? _press;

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
        box.AddChild(new MenuBanner("banner_village", "CARNET", 84f, 0.6f));
        var tabs = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        tabs.AddThemeConstantOverride("separation", 12);
        box.AddChild(tabs);
        var group = new ButtonGroup();
        _questsTab = Tab("QUÊTES", JournalPage.Quests);
        _storiesTab = Tab("HISTOIRES", JournalPage.Stories);
        _companiesTab = Tab("RENCONTRES", JournalPage.Companies);
        _facts = new Label { ThemeTypeVariation = "MutedLabel", HorizontalAlignment = HorizontalAlignment.Center };
        box.AddChild(_facts);
        _papers = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        _papers.AddThemeConstantOverride("separation", 46);
        box.AddChild(_papers);
        _companies = new CompaniesPage { Visible = false };
        box.AddChild(_companies);
        _stories = new StoriesPage { Visible = false };
        box.AddChild(_stories);
        var close = new Button { Text = "FERMER", CustomMinimumSize = new Vector2(220, 0), SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter };
        close.Pressed += Close;
        box.AddChild(close);
        WindowDressing.Dress(window);
        AddChild(new MenuFocus(window));

        Button Tab(string text, JournalPage page)
        {
            var tab = new Button { Text = text, ToggleMode = true, ButtonGroup = group, CustomMinimumSize = new Vector2(220, 0) };
            tab.Pressed += () =>
            {
                Game.Instance.Audio.Play(Sfx.Page);
                _page = page;
                Build();
            };
            tabs.AddChild(tab);
            return tab;
        }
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
    /// <param name="meet">Compagnies qui comptent, et le jour d'aujourd'hui.</param>
    /// <param name="tell">Histoires commencées.</param>
    /// <param name="page">Page à montrer d'abord.</param>
    public void Open(PaperPress? press, Func<IReadOnlyList<JournalEntry>> read, Func<(IReadOnlyList<CompanyEntry> Entries, int Today)> meet, Func<IReadOnlyList<StoryEntry>> tell, JournalPage page = JournalPage.Quests)
    {
        _press = press;
        _read = read;
        _meet = meet;
        _tell = tell;
        _page = page;
        Build();
        Visible = true;
        Game.Instance.Audio.Play(Sfx.PaperTouch, 6f);
    }

    public void Close()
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
        _questsTab.SetPressedNoSignal(_page == JournalPage.Quests);
        _storiesTab.SetPressedNoSignal(_page == JournalPage.Stories);
        _companiesTab.SetPressedNoSignal(_page == JournalPage.Companies);
        (IReadOnlyList<CompanyEntry> met, int today) = _page == JournalPage.Companies ? _meet() : (Array.Empty<CompanyEntry>(), 0);
        IReadOnlyList<StoryEntry> told = _page == JournalPage.Stories ? _tell() : Array.Empty<StoryEntry>();
        _companies.Visible = met.Count > 0;
        _stories.Visible = told.Count > 0;
        _papers.Visible = met.Count == 0 && told.Count == 0;
        if (_page == JournalPage.Stories)
        {
            _facts.Text = told.Count > 0 ? "Ce que tu as choisi ne s'efface pas. Le pays s'en souvient aussi." : string.Empty;
            if (told.Count > 0)
            {
                _stories.Show(told);
            }
            else
            {
                Blank("Pas encore d'histoire à toi.\nLes gens en ont. Parle-leur : certains cherchent quelqu'un à qui la confier.");
            }

            return;
        }

        if (_page == JournalPage.Companies)
        {
            _facts.Text = met.Count > 0 ? "Ceux qui se souviennent de toi, en bien ou en mal. Les autres ne sont que des noms croisés." : string.Empty;
            if (met.Count > 0)
            {
                _companies.Show(met, today);
            }
            else
            {
                Blank("Personne encore.\nBats-toi aux côtés d'une compagnie, ou panse ses blessés : elle finira par avoir une page ici.");
            }

            return;
        }

        IReadOnlyList<JournalEntry> entries = _read();
        _facts.Text = entries.Count > 0
            ? "Les papiers arrachés au tableau. Au comptoir de la guilde, on les fait valider, on les rend, ou on s'en désiste."
            : string.Empty;
        if (entries.Count == 0)
        {
            Blank("Rien entre ces pages, sinon des miettes.\nLe tableau du hall de la guilde ne demande qu'à être dégarni.");
            return;
        }

        foreach (JournalEntry entry in entries)
        {
            _papers.AddChild(MakeColumn(entry));
        }
    }

    private void Blank(string text)
    {
        Label empty = ItemText.Muted(text, 640f);
        empty.HorizontalAlignment = HorizontalAlignment.Center;
        empty.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        empty.AddThemeFontSizeOverride("font_size", 24);
        _papers.AddChild(empty);
    }

    private VBoxContainer MakeColumn(JournalEntry entry)
    {
        var column = new VBoxContainer { CustomMinimumSize = new Vector2(PaperSize.X, 0) };
        column.AddThemeConstantOverride("separation", 4);
        column.AddChild(new PaperSheet(entry.Paper, _press, PaperSize));
        column.AddChild(new TallyMarks(entry.Done, entry.Count, entry.Paper.Seed));
        string state = entry.Unsigned ? "À FAIRE VALIDER AU COMPTOIR" : entry.Ready ? entry.Return : entry.Reveal.Length > 0 ? $"On t'a menti. {entry.Reveal}" : $"{entry.Done} sur {entry.Count}";
        Label label = ItemText.Muted(state, PaperSize.X).Tint(entry.Ready ? Inks.Good : entry.Unsigned || entry.Reveal.Length > 0 ? Inks.Ember : Inks.Faded);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        column.AddChild(label);
        return column;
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
