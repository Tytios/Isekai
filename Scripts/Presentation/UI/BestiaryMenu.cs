using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Progression;
using Isekai.Simulation.World;

namespace Isekai.Presentation.UI;

/// <summary>Tout ce que le carnet de collection a besoin de savoir.</summary>
public sealed record CollectionFacts(Bestiary Beasts, IReadOnlyList<MonsterResource> Species, IReadOnlyList<CollectionPageResource> Pages, IReadOnlyList<MonsterResource> Monsters,
    IReadOnlyList<FishResource> Fish, IReadOnlyList<GatherNodeResource> Gathering, IReadOnlyDictionary<string, ItemResource> Items, FishingSave FishLog, CollectionSave Collection, Func<CollectionKind, string, bool> Has);

/// <summary>
/// Bestiaire (touche B) : toutes les espèces, du rang E au rang S. Une espèce jamais croisée n'est qu'une
/// silhouette ; en la combattant, puis en l'abattant plusieurs fois, sa page se remplit. Deux autres onglets, tenus de la
/// même main : les poissons, les plantes et les pierres (§11.17).
/// </summary>
public partial class BestiaryMenu : MenuWindow
{
    private readonly Dictionary<CollectionKind, Button> _tabs = new();
    private readonly Dictionary<CollectionKind, string> _chosenOn = new();
    private CollectionFacts _all = null!;
    private Bestiary _known = null!;
    private VBoxContainer _ranks = null!;
    private VBoxContainer _page = null!;
    private Label _facts = null!;

    /// <summary>L'onglet ouvert.</summary>
    public CollectionKind Page { get; set; }

    private string Chosen
    {
        get => _chosenOn.GetValueOrDefault(Page) ?? string.Empty;
        set => _chosenOn[Page] = value;
    }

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
        SetUp("banner_deck", "COLLECTION", InputActions.Bestiary, new Vector2(1240, 860));
        var tabs = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        tabs.AddThemeConstantOverride("separation", 12);
        Box.AddChild(tabs);
        var group = new ButtonGroup();
        foreach ((CollectionKind kind, string text) in new[] { (CollectionKind.Beasts, "BÊTES"), (CollectionKind.Fish, "POISSONS"), (CollectionKind.Finds, "PLANTES ET PIERRES") })
        {
            var tab = new Button { Text = text, ToggleMode = true, ButtonGroup = group, CustomMinimumSize = new Vector2(240, 0) }.WithGlyph();
            tab.Pressed += () =>
            {
                Game.Instance.Audio.Play(Sfx.Page);
                Page = kind;
                Refresh();
            };
            tabs.AddChild(tab);
            _tabs[kind] = tab;
        }

        _facts = Line(string.Empty, "MutedLabel", HorizontalAlignment.Center);
        Box.AddChild(_facts);
        var columns = new HBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        columns.AddThemeConstantOverride("separation", 26);
        Box.AddChild(columns);
        var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(700, 560), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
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

    public void Open(CollectionFacts all)
    {
        (_all, _known) = (all, all.Beasts);
        if (_chosenOn.GetValueOrDefault(CollectionKind.Beasts) is not { } last || all.Species.All(m => m.Id != last))
        {
            List<MonsterResource> ordered = all.Species.OrderBy(m => m.Level).ToList();
            _chosenOn[CollectionKind.Beasts] = (ordered.LastOrDefault(m => _known.Met(m.Id)) ?? ordered.FirstOrDefault())?.Id ?? string.Empty;
        }

        Refresh();
        Show();
    }

    private void Refresh()
    {
        _tabs[Page].ButtonPressed = true;
        ItemText.Clear(_ranks);
        ItemText.Clear(_page);
        foreach (CollectionPageResource page in _all.Pages.Where(p => p.Kind == Page))
        {
            CollectionPage sheet = page.ToPage(_all.Monsters);
            int found = Collection.CountOn(sheet, id => _all.Has(Page, id));
            Color color = Page == CollectionKind.Beasts && page.Region.Length == 0 ? RankColor(page.Rank) : Inks.Awakening;
            var head = new HBoxContainer();
            head.AddThemeConstantOverride("separation", 14);
            head.AddChild(new Label { Text = page.Title, ThemeTypeVariation = "NoticeLabel" }.Tint(color));
            head.AddChild(Line(_all.Collection.Rewarded.Contains(page.Id) ? "page dessinée" : found == sheet.Entries.Count ? "page pleine : ta mère voudra voir ça" : $"{found} sur {sheet.Entries.Count}")
                .Tint(found == sheet.Entries.Count ? Inks.Gold : Inks.Faded));
            _ranks.AddChild(head);
            _ranks.AddChild(ItemSlot.Grid(Page == CollectionKind.Beasts ? _all.Monsters.Where(page.Holds).OrderBy(m => m.Level).ThenBy(m => m.Name, StringComparer.CurrentCulture).Select(Slot) : page.Entries.Select(Slot), 7, 0, 86f));
        }

        if (Page == CollectionKind.Beasts)
        {
            _facts.Text = $"{_all.Species.Count(m => _known.Met(m.Id))} espèces croisées sur {_all.Species.Count}. Il faut en abattre {Bestiary.KillsToKnow} pour bien connaître une espèce.";
            // Les gens ne se collectionnent pas, mais on retient à qui l'on a eu affaire.
            List<MonsterResource> people = _all.Species.Except(_all.Monsters).OrderBy(m => m.Level).ThenBy(m => m.Name, StringComparer.CurrentCulture).ToList();
            if (people.Count > 0)
            {
                _ranks.AddChild(new Label { Text = "MAUVAISES RENCONTRES", ThemeTypeVariation = "NoticeLabel" }.Tint(Inks.Faded));
                _ranks.AddChild(ItemSlot.Grid(people.Select(Slot), 7, 0, 86f));
            }

            if (_all.Species.FirstOrDefault(m => m.Id == Chosen) is { } chosen)
            {
                Write(chosen);
            }

            return;
        }

        List<string> entries = _all.Pages.Where(p => p.Kind == Page).SelectMany(p => p.Entries).ToList();
        _facts.Text = $"{entries.Count(id => _all.Has(Page, id))} trouvés sur {entries.Count}. Une page pleine se montre à ta mère, à la Croisée.";
        if (Chosen.Length == 0)
        {
            Chosen = entries.FirstOrDefault(id => _all.Has(Page, id)) ?? entries.FirstOrDefault() ?? string.Empty;
        }

        if (_all.Items.GetValueOrDefault(Chosen) is { } item)
        {
            Write(item);
        }
    }

    /// <summary>Un poisson, une plante ou une pierre.</summary>
    private ItemSlot Slot(string id)
    {
        bool found = _all.Has(Page, id);
        ItemResource? item = _all.Items.GetValueOrDefault(id);
        string count = !found ? string.Empty : Page == CollectionKind.Fish ? $"{_all.FishLog.Best[id]}" : $"×{_all.Collection.Found[id]}";
        var slot = new ItemSlot(found ? item?.Icon : null, found ? item?.Name ?? id : "Inconnu", count, id == Chosen, "?", 86f);
        slot.Pressed += () =>
        {
            Game.Instance.Audio.PlayUi(UiSound.Click);
            Chosen = id;
            Refresh();
        };
        return slot;
    }

    private void Write(ItemResource item)
    {
        bool found = _all.Has(Page, item.Id);
        if (found)
        {
            _page.AddChild(new TextureRect { Texture = item.Icon, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, CustomMinimumSize = new Vector2(0, 220) });
        }

        _page.AddChild(new Label { Text = found ? item.Name.ToUpperInvariant() : "PAGE BLANCHE", ThemeTypeVariation = "NoticeLabel" });
        if (found)
        {
            _page.AddChild(ItemText.Muted(item.Description, 430f));
        }

        if (Page == CollectionKind.Fish && _all.Fish.FirstOrDefault(f => f.Item.Id == item.Id) is { } fish)
        {
            if (found)
            {
                _page.AddChild(ItemText.Muted($"Ta plus belle prise : {_all.FishLog.Best[item.Id]} cm. On en a vu de {fish.MaxSize} cm.", 430f).Tint(Inks.Gold));
            }

            foreach (string clue in CluesOf(fish))
            {
                _page.AddChild(ItemText.Muted(clue, 430f).Tint(Inks.Halo));
            }
        }
        else if (Page == CollectionKind.Finds)
        {
            if (found)
            {
                _page.AddChild(ItemText.Muted($"Récoltés : {_all.Collection.Found[item.Id]}.", 430f).Tint(Inks.Gold));
            }

            foreach (string clue in _all.Gathering.Where(g => g.ItemId == item.Id).Select(ClueOf).Distinct())
            {
                _page.AddChild(ItemText.Muted(clue, 430f).Tint(Inks.Halo));
            }
        }
    }

    /// <summary>Quand et où il mord. Des indices, pas un mode d'emploi.</summary>
    private static IEnumerable<string> CluesOf(FishResource fish)
    {
        yield return fish switch
        {
            { IsRare: true, Far: > 0 } => "Il ne vit que dans quelques coins, près de la Croisée.",
            { IsRare: true } => "Il ne vit que dans quelques coins, toujours les mêmes.",
            { Near: >= 30 } => "Très loin de la Croisée, dans des eaux que personne ne garde.",
            { Near: >= 15 } => "Loin de la Croisée.",
            { Near: > 0 } => "À quelque distance de la Croisée.",
            _ => "Dans toutes les eaux.",
        };
        yield return fish.Seasons.Count == 0 ? "Toute l'année." : $"Saisons : {string.Join(", ", fish.Seasons.Select(s => GameTranslation.Say(WeatherClock.NameOf(s))))}.";
        if (fish.To - fish.From < 24f)
        {
            yield return $"Il mord de {fish.From:0} h à {fish.To:0} h.";
        }

        if (fish.LikesRain)
        {
            yield return "La pluie le met en appétit.";
        }
    }

    private static string ClueOf(GatherNodeResource node) => node.Feature switch
    {
        HexFeature.Trees => "Au pied des arbres.",
        HexFeature.Rock => "Contre les rochers.",
        HexFeature.Hill => "Sur les collines.",
        _ => "À découvert, dans l'herbe.",
    };

    private ItemSlot Slot(MonsterResource monster)
    {
        bool met = _known.Met(monster.Id);
        int kills = _known.Kills(monster.Id);
        var slot = new ItemSlot(met ? monster.Portrait : null, met ? monster.Name : "Inconnu", kills > 0 ? $"×{kills}" : string.Empty, monster.Id == Chosen, "?", 86f);
        slot.Pressed += () =>
        {
            Game.Instance.Audio.PlayUi(UiSound.Click);
            Chosen = monster.Id;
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
            if (WhereIs(monster) is { } clue)
            {
                _page.AddChild(ItemText.Muted(clue, 430f).Tint(Inks.Halo));
            }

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
        if (WhereIs(monster) is { } where)
        {
            _page.AddChild(ItemText.Muted(where, 430f).Tint(Inks.Halo));
        }

        if (!_known.Knows(monster.Id))
        {
            _page.AddChild(ItemText.Muted($"Abattus : {_known.Kills(monster.Id)}. Encore {Bestiary.KillsToKnow - _known.Kills(monster.Id)} pour connaître ses forces et ce qu'on en tire.", 430f).Tint(Inks.Halo));
            return;
        }

        _page.AddChild(ItemText.Muted($"PV {monster.MaxHp}   ·   ARMURE {monster.Armor}   ·   PD {monster.DecisionPoints}   ·   ABATTUS {_known.Kills(monster.Id)}", 430f).Tint(Inks.Text));
        _page.AddChild(ItemText.Muted("Attaques : " + string.Join(", ", monster.Deck.Select(c => c.Name)) + ".", 430f));
        var loot = monster.Loot.Where(l => l.Item is { IsJunk: false }).Select(l => l.Item!.Name).Distinct().ToList();
        if (loot.Count > 0)
        {
            _page.AddChild(ItemText.Muted("On en tire : " + string.Join(", ", loot) + ".", 430f).Tint(Inks.Gold));
        }
    }

    /// <summary>Où chercher une espèce qui ne vit que quelque part.</summary>
    private static string? WhereIs(MonsterResource monster) => monster switch
    {
        { Region: "essarts", IsBoss: false } => "Dans les bois autour des Essarts.",
        { Region: "valronce", IsBoss: false } => "Dans les vergers autour de Valronce.",
        { Region: "hauteclame", IsBoss: false } => "Sur les hauteurs, autour de Hauteclame.",
        { Region: "essarts" } => "Quelque part au-delà des Essarts. Elle laisse des traces.",
        { Region: "valronce" } => "Quelque part au-delà de Valronce. Elle laisse des traces.",
        { Region: "hauteclame" } => "Quelque part au-delà de Hauteclame. Il laisse des traces.",
        { WildDistance: >= 60 } => "Très loin de la Croisée.",
        { WildDistance: >= 15 } => "Loin de la Croisée.",
        _ => null,
    };
}
