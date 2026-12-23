using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Simulation.Common;
using Isekai.Simulation.World;

namespace Isekai.Presentation.UI;

/// <summary>
/// Bestiaire (touche B) : toutes les espèces, du rang E au rang S. Une espèce jamais croisée n'est qu'une
/// silhouette ; en la combattant, puis en l'abattant plusieurs fois, sa page se remplit.
/// </summary>
public partial class BestiaryMenu : MenuWindow
{
    private Bestiary _known = null!;
    private IReadOnlyList<MonsterResource> _species = Array.Empty<MonsterResource>();
    private VBoxContainer _ranks = null!;
    private VBoxContainer _page = null!;
    private Label _facts = null!;
    private string _chosen = string.Empty;

    /// <summary>Couleur d'un rang, du plus commun au plus redouté.</summary>
    public static Color RankColor(MonsterRank rank) => rank switch
    {
        MonsterRank.E => Inks.Faded,
        MonsterRank.D => Inks.Good,
        MonsterRank.C => Inks.Awakening,
        MonsterRank.B => Inks.Amethyst,
        MonsterRank.A => Inks.Gold,
        _ => Inks.Ember,
    };

    public override void _Ready()
    {
        SetUp("banner_deck", "BESTIAIRE", InputActions.Bestiary, new Vector2(1240, 860));
        _facts = Line(string.Empty, "MutedLabel", HorizontalAlignment.Center);
        Box.AddChild(_facts);
        var columns = new HBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        columns.AddThemeConstantOverride("separation", 26);
        Box.AddChild(columns);
        var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(700, 610), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        columns.AddChild(scroll);
        _ranks = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _ranks.AddThemeConstantOverride("separation", 8);
        scroll.AddChild(_ranks);
        var panel = new PanelContainer { ThemeTypeVariation = "Row", CustomMinimumSize = new Vector2(460, 0), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        columns.AddChild(panel);
        _page = new VBoxContainer();
        _page.AddThemeConstantOverride("separation", 8);
        panel.AddChild(_page);
    }

    public void Open(Bestiary known, IEnumerable<MonsterResource> species)
    {
        _known = known;
        _species = species.OrderBy(m => m.Level).ThenBy(m => m.Name, StringComparer.CurrentCulture).ToList();
        if (_species.All(m => m.Id != _chosen))
        {
            _chosen = (_species.LastOrDefault(m => known.Met(m.Id)) ?? _species.FirstOrDefault())?.Id ?? string.Empty;
        }

        Refresh();
        Show();
    }

    private void Refresh()
    {
        _facts.Text = $"{_species.Count(m => _known.Met(m.Id))} espèces croisées sur {_species.Count}. Il faut en abattre {Bestiary.KillsToKnow} pour bien connaître une espèce.";
        ItemText.Clear(_ranks);
        foreach (IGrouping<MonsterRank, MonsterResource> rank in _species.GroupBy(m => m.Rank))
        {
            _ranks.AddChild(new Label { Text = $"RANG {rank.Key}", ThemeTypeVariation = "NoticeLabel" }.Tint(RankColor(rank.Key)));
            _ranks.AddChild(ItemSlot.Grid(rank.Select(Slot), 7, 0, 86f));
        }

        ItemText.Clear(_page);
        if (_species.FirstOrDefault(m => m.Id == _chosen) is { } chosen)
        {
            Write(chosen);
        }
    }

    private ItemSlot Slot(MonsterResource monster)
    {
        bool met = _known.Met(monster.Id);
        int kills = _known.Kills(monster.Id);
        var slot = new ItemSlot(met ? monster.Portrait : null, met ? monster.Name : "Inconnu", kills > 0 ? $"×{kills}" : string.Empty, monster.Id == _chosen, "?", 86f);
        slot.Pressed += () =>
        {
            Game.Instance.Audio.PlayUi(UiSound.Click);
            _chosen = monster.Id;
            Refresh();
        };
        return slot;
    }

    private void Write(MonsterResource monster)
    {
        Color color = RankColor(monster.Rank);
        if (!_known.Met(monster.Id))
        {
            _page.AddChild(new Label { Text = "PAGE BLANCHE", ThemeTypeVariation = "NoticeLabel" });
            _page.AddChild(new Label { Text = $"RANG {monster.Rank}", ThemeTypeVariation = "NoticeLabel" }.Tint(color));
            _page.AddChild(ItemText.Muted("Personne ici ne sait la décrire, ou personne n'est revenu pour le faire.", 430f));
            return;
        }

        _page.AddChild(new TextureRect
        {
            Texture = monster.Portrait,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            CustomMinimumSize = new Vector2(0, 250),
            ClipContents = true,
        });
        _page.AddChild(new Label { Text = monster.Name.ToUpperInvariant(), ThemeTypeVariation = "NoticeLabel" });
        _page.AddChild(new Label { Text = $"RANG {monster.Rank}  ·  NIVEAU {monster.Level}", ThemeTypeVariation = "NoticeLabel" }.Tint(color));
        _page.AddChild(ItemText.Muted(monster.Lore, 430f));
        if (!_known.Knows(monster.Id))
        {
            _page.AddChild(ItemText.Muted($"Abattus : {_known.Kills(monster.Id)}. Encore {Bestiary.KillsToKnow - _known.Kills(monster.Id)} pour connaître ses forces et ce qu'on en tire.", 430f).Tint(Inks.Halo));
            return;
        }

        _page.AddChild(ItemText.Muted($"PV {monster.MaxHp}   ·   ARMURE {monster.Armor}   ·   PD {monster.DecisionPoints}   ·   ABATTUS {_known.Kills(monster.Id)}", 430f).Tint(Inks.Text));
        _page.AddChild(ItemText.Muted("Attaques : " + string.Join(", ", monster.Deck.Select(c => c.Name)) + ".", 430f));
        var loot = monster.Loot.Where(l => l.Item is not null).Select(l => l.Item!.Name).Distinct().ToList();
        if (loot.Count > 0)
        {
            _page.AddChild(ItemText.Muted("On en tire : " + string.Join(", ", loot) + ".", 430f).Tint(Inks.Gold));
        }
    }
}
