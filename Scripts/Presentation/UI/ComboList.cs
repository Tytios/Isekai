using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Isekai.Presentation.UI;

/// <summary>
/// Un enchaînement tel qu'on le lit : ses cartes dans l'ordre et ce qu'il rapporte. <c>Missing</c> dit pourquoi il n'est
/// pas jouable aujourd'hui (carte trop peu entraînée, ou absente du deck). <c>IsSecret</c> : caché et jamais réussi.
/// </summary>
public sealed record ComboLine(string Name, string Description, IReadOnlyList<(string Name, Texture2D? Art)> Cards, int Damage, int PerfectDamage, string? Missing, bool IsSecret);

/// <summary>Liste des enchaînements des armes portées (§7.11), pour l'écran Deck et le deck en combat.</summary>
public static class ComboList
{
    /// <summary>Remplit <paramref name="box"/> : les prêts d'abord, puis ceux qui demandent encore quelque chose.</summary>
    public static void Fill(Container box, IReadOnlyList<ComboLine> combos, float width)
    {
        ItemText.Clear(box);
        box.Visible = combos.Count > 0;
        if (combos.Count == 0)
        {
            return;
        }

        box.AddChild(new Label { Text = "ENCHAÎNEMENTS", ThemeTypeVariation = "NoticeLabel" }.Tint(Inks.Gold));
        box.AddChild(ItemText.Muted("Joue ces cartes à la suite sur la même cible, puis appuie au bon moment : un coup est offert.", width));
        foreach (ComboLine combo in combos.OrderBy(c => c.IsSecret ? 2 : c.Missing is null ? 0 : 1))
        {
            box.AddChild(Row(combo, width));
        }
    }

    private static PanelContainer Row(ComboLine combo, float width)
    {
        var panel = new PanelContainer { ThemeTypeVariation = "Row", CustomMinimumSize = new Vector2(width, 0) };
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 2);
        panel.AddChild(column);
        if (combo.IsSecret)
        {
            column.AddChild(new Label { Text = "? ? ?", ThemeTypeVariation = "NoticeLabel" }.Tint(Inks.Faded));
            column.AddChild(ItemText.Muted("Ton arme garde un secret. Essaie d'autres suites de cartes.", width - 30f));
            return panel;
        }

        bool ready = combo.Missing is null;
        var head = new HBoxContainer();
        head.AddThemeConstantOverride("separation", 10);
        head.AddChild(new Label { Text = combo.Name.ToUpperInvariant(), ThemeTypeVariation = "NoticeLabel", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }.Tint(ready ? Inks.Gold : Inks.Faded));
        head.AddChild(new Label { Text = $"+{combo.Damage}, parfait +{combo.PerfectDamage}", ThemeTypeVariation = "MutedLabel" });
        column.AddChild(head);

        var cards = new HBoxContainer();
        cards.AddThemeConstantOverride("separation", 8);
        for (int i = 0; i < combo.Cards.Count; i++)
        {
            if (i > 0)
            {
                cards.AddChild(new Label { Text = "›", ThemeTypeVariation = "MutedLabel" });
            }

            if (combo.Cards[i].Art is { } art)
            {
                cards.AddChild(CombatHud.Thumbnail(art, new Vector2(34, 34)));
            }

            cards.AddChild(new Label { Text = combo.Cards[i].Name });
        }

        cards.Modulate = ready ? Colors.White : new Color(1f, 1f, 1f, 0.6f);
        column.AddChild(cards);
        if (combo.Missing is { } missing)
        {
            column.AddChild(ItemText.Muted(missing, width - 30f).Tint(Inks.Halo));
        }

        return panel;
    }
}
