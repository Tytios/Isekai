using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Presentation.Town;

namespace Isekai.Presentation.UI;

/// <summary>Une histoire telle que le carnet la raconte.</summary>
/// <param name="Title">Titre.</param>
/// <param name="Notes">Une ligne par choix fait, dans l'ordre.</param>
/// <param name="Goal">Ce qu'il reste à faire (vide : l'histoire est finie).</param>
public sealed record StoryEntry(string Title, IReadOnlyList<string> Notes, string Goal)
{
    /// <summary>Pistes d'enquête pas encore suivies.</summary>
    public IReadOnlyList<string> Leads { get; init; } = System.Array.Empty<string>();
}

/// <summary>Page « Histoires » du carnet : ce qu'on a choisi, avec ses mots, et la suite s'il y en a une.</summary>
public partial class StoriesPage : ScrollContainer
{
    private readonly VBoxContainer _list = new() { SizeFlagsHorizontal = SizeFlags.ExpandFill };

    public StoriesPage()
    {
        SizeFlagsVertical = SizeFlags.ExpandFill;
        HorizontalScrollMode = ScrollMode.Disabled;
        _list.AddThemeConstantOverride("separation", 14);
        AddChild(_list);
    }

    public void Show(IReadOnlyList<StoryEntry> entries)
    {
        foreach (Node child in _list.GetChildren())
        {
            child.QueueFree();
        }

        // Celles qui attendent d'abord.
        foreach (StoryEntry entry in entries.OrderBy(e => e.Goal.Length == 0))
        {
            var panel = new PanelContainer { ThemeTypeVariation = "Row", SizeFlagsHorizontal = SizeFlags.ExpandFill };
            _list.AddChild(panel);
            var box = new VBoxContainer();
            box.AddThemeConstantOverride("separation", 8);
            panel.AddChild(box);
            box.AddChild(Line(entry.Title.ToUpperInvariant(), 24, Inks.Gold));
            foreach (string note in entry.Notes)
            {
                box.AddChild(Line(note, 19, null));
            }

            box.AddChild(entry.Goal.Length > 0 ? Line("À FAIRE : " + entry.Goal, 20, Inks.Halo) : Line("C'est fini. Pour moi, en tout cas.", 19, Inks.Faded));
            foreach (string lead in entry.Leads)
            {
                box.AddChild(Line("·  " + lead, 19, Inks.Text));
            }
        }
    }

    private static Label Line(string text, int size, Color? color)
    {
        var label = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        label.AddThemeFontSizeOverride("font_size", size);
        if (color is { } ink)
        {
            label.AddThemeColorOverride("font_color", ink);
        }

        return label;
    }
}
