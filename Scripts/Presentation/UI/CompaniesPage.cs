using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Presentation.Town;
using Isekai.Simulation.Living;

namespace Isekai.Presentation.UI;

/// <summary>Une compagnie telle que le carnet la montre.</summary>
/// <param name="State">Ce que le monde sait d'elle.</param>
/// <param name="Members">Ses membres, s'ils sont dans la région.</param>
/// <param name="Temper">Leur caractère (« serviables »), s'ils sont dans la région.</param>
/// <param name="Traveling">Ils marchent avec le héros en ce moment.</param>
public sealed record CompanyEntry(CompanyState State, IReadOnlyList<string> Members, string Temper, bool Traveling);

/// <summary>
/// Page « Rencontres » du carnet : les compagnies qui comptent pour le héros, en bien ou en mal. Les autres n'y sont
/// pas (demande de l'auteur du 25/12/2026).
/// </summary>
public partial class CompaniesPage : HBoxContainer
{
    private const float PageWidth = 590f;

    private readonly VBoxContainer _names = new();
    private readonly VBoxContainer _page = new();
    private IReadOnlyList<CompanyEntry> _entries = Array.Empty<CompanyEntry>();
    private string _chosen = string.Empty;
    private int _today;

    public CompaniesPage()
    {
        SizeFlagsVertical = SizeFlags.ExpandFill;
        AddThemeConstantOverride("separation", 24);
        var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(530, 0), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        AddChild(scroll);
        _names.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _names.AddThemeConstantOverride("separation", 8);
        scroll.AddChild(_names);
        var panel = new PanelContainer { ThemeTypeVariation = "Row", CustomMinimumSize = new Vector2(PageWidth + 40f, 0), SizeFlagsHorizontal = SizeFlags.ExpandFill };
        AddChild(panel);
        _page.AddThemeConstantOverride("separation", 10);
        panel.AddChild(_page);
    }

    public static Color BondColor(Affiliation bond) => bond switch
    {
        Affiliation.Allied => Inks.Gold,
        Affiliation.Known => Inks.Halo,
        Affiliation.Rival => Inks.Ember,
        _ => Inks.Faded,
    };

    public static string BondName(Affiliation bond) => bond switch
    {
        Affiliation.Allied => "ALLIÉS",
        Affiliation.Known => "AMIS",
        Affiliation.Rival => "FÂCHÉS",
        _ => "INCONNUS",
    };

    /// <summary>Ce que ce lien change, en clair.</summary>
    public static string BondEffect(Affiliation bond) => bond switch
    {
        Affiliation.Allied => "Ils viennent bien plus souvent à ton secours, et voyagent avec toi à moitié prix.",
        Affiliation.Known => "Ils viennent plus volontiers t'aider quand un combat tourne mal.",
        Affiliation.Rival => "Ils ne voyagent plus avec toi et t'aident à contrecœur. Panse leurs blessés, ou gagne à leurs côtés, et cela passera.",
        _ => string.Empty,
    };

    public void Show(IReadOnlyList<CompanyEntry> entries, int today)
    {
        (_entries, _today) = (entries, today);
        if (_entries.All(e => e.State.Id != _chosen))
        {
            _chosen = _entries.FirstOrDefault()?.State.Id ?? string.Empty;
        }

        Refresh();
    }

    private void Refresh()
    {
        ItemText.Clear(_names);
        ItemText.Clear(_page);
        var group = new ButtonGroup();
        foreach (CompanyEntry entry in _entries)
        {
            _names.AddChild(Row(entry, group));
        }

        if (_entries.FirstOrDefault(e => e.State.Id == _chosen) is { } chosen)
        {
            Write(chosen);
        }
    }

    private Button Row(CompanyEntry entry, ButtonGroup group)
    {
        CompanyState company = entry.State;
        var row = new Button { ToggleMode = true, ButtonGroup = group, ButtonPressed = company.Id == _chosen, CustomMinimumSize = new Vector2(0, 84), SizeFlagsHorizontal = SizeFlags.ExpandFill };
        var line = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        line.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect, LayoutPresetMode.KeepSize, 12);
        line.AddThemeConstantOverride("separation", 14);
        row.AddChild(line);
        line.AddChild(new CompanyCrest(company.Name, BondColor(company.Bond), !company.Alive, 60f));
        var words = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore };
        words.AddThemeConstantOverride("separation", 0);
        line.AddChild(words);
        words.AddChild(new Label { Text = company.Name, ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis }.Tint(company.Alive ? Inks.Text : Inks.Faded));
        words.AddChild(new Label { Text = company.Alive ? $"{BondName(company.Bond)}  ·  RANG {company.Rank}" : "TOMBÉS", ThemeTypeVariation = "MutedLabel" }.Tint(company.Alive ? BondColor(company.Bond) : Inks.Faded));
        row.Pressed += () =>
        {
            Game.Instance.Audio.PlayUi(UiSound.Click);
            _chosen = company.Id;
            ItemText.Clear(_page);
            Write(entry);
        };
        return row;
    }

    private void Write(CompanyEntry entry)
    {
        CompanyState company = entry.State;
        Color color = BondColor(company.Bond);
        var head = new HBoxContainer();
        head.AddThemeConstantOverride("separation", 20);
        _page.AddChild(head);
        head.AddChild(new CompanyCrest(company.Name, color, !company.Alive, 120f));
        var title = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        head.AddChild(title);
        title.AddChild(new Label { Text = company.Name.ToUpperInvariant(), ThemeTypeVariation = "NoticeLabel", AutowrapMode = TextServer.AutowrapMode.WordSmart });
        title.AddChild(new Label { Text = company.Alive ? $"RANG {company.Rank}" : $"TOMBÉS AU RANG {company.Rank}" }.Tint(company.Alive ? BoardPaper.RankColor(company.Rank).Lightened(0.35f) : Inks.Faded));

        if (company.Alive)
        {
            title.AddChild(new Label { Text = BondName(company.Bond) }.Tint(color));
            _page.AddChild(new BondGauge(company.Reputation, color));
            _page.AddChild(ItemText.Muted(BondEffect(company.Bond), PageWidth).Tint(Inks.Text));
            _page.AddChild(ItemText.Muted(
                entry.Traveling ? "Ils voyagent avec toi." : entry.Members.Count == 0 ? $"Ils sont {company.Size}, loin d'ici." : $"Des gens {entry.Temper}, dans la région.", PageWidth));
            if (entry.Members.Count > 0)
            {
                _page.AddChild(ItemText.Muted(string.Join("  ·  ", entry.Members), PageWidth));
            }
        }
        else
        {
            _page.AddChild(ItemText.Muted("Leur table est restée libre, à la guilde. Personne ne s'y assied.", PageWidth).Tint(Inks.Text));
        }

        _page.AddChild(new HSeparator());
        _page.AddChild(new Label { Text = "CE QU'ON A VÉCU", ThemeTypeVariation = "NoticeLabel" });
        foreach (CompanyMemory memory in company.Memories.Reverse())
        {
            int weight = Companies.Weight(memory.Kind);
            _page.AddChild(ItemText.Muted($"{When(memory.Day)}, {Tell(memory)}", PageWidth).Tint(weight > 0 ? Inks.Good : weight < 0 ? Inks.Ember : Inks.Faded));
        }
    }

    private string When(int day) => (_today - day) switch
    {
        <= 0 => "Aujourd'hui",
        1 => "Hier",
        var days => $"Il y a {days} jours",
    };

    private static string Tell(CompanyMemory memory)
    {
        string against = memory.Subject.Length > 0 ? $" ({memory.Subject})" : string.Empty;
        return memory.Kind switch
        {
            CompanyDeed.CameToHelp => $"tu as rejoint leur combat, et vous avez gagné{against}.",
            CompanyDeed.FoughtTogether => $"ils ont rejoint le tien, et vous avez gagné{against}.",
            CompanyDeed.Tended => "tu as pansé leurs blessés.",
            CompanyDeed.LostOne => $"{memory.Subject} a laissé sa vie à tes côtés.",
            CompanyDeed.Abandoned => $"tu as fui leur combat{against}. Eux y étaient encore.",
            CompanyDeed.Promoted => $"ils ont gagné le rang {memory.Subject}.",
            _ => "ils ne sont pas revenus.",
        };
    }
}

/// <summary>Où en est le lien : à gauche la fâcherie, à droite l'alliance, un cran à chaque seuil.</summary>
public partial class BondGauge : Control
{
    private const float Low = -30f;
    private const float High = 40f;

    private readonly int _value;
    private readonly Color _color;

    public BondGauge(int value, Color color)
    {
        (_value, _color) = (value, color);
        CustomMinimumSize = new Vector2(0, 22);
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public BondGauge()
    {
    }

    public override void _Draw()
    {
        float y = Size.Y * 0.5f;
        DrawRect(new Rect2(0f, y - 4f, Size.X, 8f), Inks.Hollow);
        float from = At(0), to = At(_value);
        DrawRect(new Rect2(Mathf.Min(from, to), y - 4f, Mathf.Abs(to - from), 8f), _color);
        foreach (int step in new[] { -10, 0, 10, Companies.AlliedFrom })
        {
            DrawLine(new Vector2(At(step), y - 9f), new Vector2(At(step), y + 9f), Inks.Faded, step == 0 ? 3f : 1.5f, true);
        }

        DrawCircle(new Vector2(to, y), 8f, _color);

        float At(float value) => Mathf.Clamp((value - Low) / (High - Low), 0f, 1f) * Size.X;
    }
}
