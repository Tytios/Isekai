using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;

namespace Isekai.Presentation.UI;

/// <summary>
/// Le deck pendant un combat (touche Deck, §7.12) : toutes ses cartes et l'endroit où elles se trouvent, puis les
/// enchaînements de l'arme. L'ordre de la pioche reste caché. On ne fait que lire, et le sablier continue de couler.
/// </summary>
public partial class FightDeckMenu : MenuWindow
{
    private const float ComboWidth = 500f;
    private VBoxContainer _cards = null!;
    private VBoxContainer _combos = null!;
    private Label _time = null!;
    private Func<double> _timeLeft = () => 0;

    /// <summary>Une carte et l'endroit où elle est (« EN MAIN », « DANS LA PIOCHE »…).</summary>
    public sealed record Entry(string Place, string Name, string Cost, string Description, Texture2D? Art);

    public override void _Ready()
    {
        SetUp("banner_deck", "DECK", InputActions.Deck, new Vector2(1180, 0), 0.2f);
        _time = Line(string.Empty, "NoticeLabel", HorizontalAlignment.Center);
        Box.AddChild(_time);
        var columns = new HBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        columns.AddThemeConstantOverride("separation", 26);
        Box.AddChild(columns);
        _cards = Column(columns, 600f);
        _combos = Column(columns, ComboWidth + 14f);
    }

    public void Open(IReadOnlyList<Entry> cards, IReadOnlyList<ComboLine> combos, Func<double> timeLeft)
    {
        _timeLeft = timeLeft;
        ItemText.Clear(_cards);
        foreach (IGrouping<string, Entry> place in cards.GroupBy(c => c.Place))
        {
            _cards.AddChild(new Label { Text = $"{place.Key}  ·  {place.Count()}", ThemeTypeVariation = "NoticeLabel" }.Tint(Inks.Halo));
            foreach (IGrouping<Entry, Entry> same in place.GroupBy(c => c))
            {
                _cards.AddChild(Row(same.Key, same.Count()));
            }
        }

        ComboList.Fill(_combos, combos, ComboWidth);
        Show();
    }

    /// <summary>La fenêtre cache le sablier du combat : elle montre donc le temps qui reste.</summary>
    public override void _Process(double delta)
    {
        if (IsOpen)
        {
            int left = Mathf.CeilToInt(Math.Max(0, _timeLeft()));
            _time.Text = $"TEMPS RESTANT  ·  {left / 60}:{left % 60:00}";
            _time.Tint(left <= 10 ? Inks.Ember : Inks.Text);
        }
    }

    /// <summary>Referme sans attendre le joueur : le tour se joue, il doit voir le terrain.</summary>
    public void Shut() => Close();

    private static VBoxContainer Column(Container parent, float width)
    {
        var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(width, 560), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        parent.AddChild(scroll);
        var column = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        column.AddThemeConstantOverride("separation", 8);
        scroll.AddChild(column);
        return column;
    }

    private static PanelContainer Row(Entry card, int count)
    {
        var panel = new PanelContainer { ThemeTypeVariation = "Row" };
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 12);
        panel.AddChild(row);
        if (card.Art is { } art)
        {
            row.AddChild(CombatHud.Thumbnail(art, new Vector2(56, 56)));
        }

        var text = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        text.AddThemeConstantOverride("separation", 0);
        text.AddChild(new Label { Text = count > 1 ? $"{card.Name}  ×{count}" : card.Name });
        text.AddChild(ItemText.Muted(card.Description, 400f));
        row.AddChild(text);
        row.AddChild(new Label { Text = card.Cost, ThemeTypeVariation = "NoticeLabel", SizeFlagsVertical = Control.SizeFlags.ShrinkCenter });
        return panel;
    }
}
