using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Town;

namespace Isekai.Presentation.UI;

/// <summary>
/// Case d'objet : une icône, une quantité, un cadre qui s'allume quand elle est choisie. La même
/// partout (sac, équipement, étal, atelier), pour qu'un objet se reconnaisse d'un coup d'œil.
/// </summary>
public partial class ItemSlot : Button
{
    /// <param name="icon">Icône (<c>null</c> : case vide).</param>
    /// <param name="hint">Infobulle.</param>
    /// <param name="corner">Texte du coin (quantité, prix).</param>
    /// <param name="selected">Case choisie.</param>
    /// <param name="emptyText">Nom de l'emplacement, écrit quand la case est vide.</param>
    /// <param name="size">Côté.</param>
    /// <param name="badge">Marque en haut à gauche (demandé par une quête).</param>
    /// <param name="top">Texte en haut à droite (quantité, quand le bas porte un prix).</param>
    public ItemSlot(Texture2D? icon, string hint, string corner = "", bool selected = false, string emptyText = "", float size = 76f, string badge = "", string top = "")
    {
        ThemeTypeVariation = "SlotButton";
        CustomMinimumSize = new Vector2(size, size);
        ToggleMode = true;
        ButtonPressed = selected;
        TooltipText = hint;
        SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
        if (icon is not null)
        {
            var art = new TextureRect { Texture = icon, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered, MouseFilter = MouseFilterEnum.Ignore };
            art.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect, LayoutPresetMode.Minsize, 5);
            AddChild(art);
        }
        else if (emptyText.Length > 0)
        {
            var name = new Label { Text = emptyText, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart, MouseFilter = MouseFilterEnum.Ignore }.Tint(new Color(0.55f, 0.64f, 0.78f));
            name.AddThemeFontSizeOverride("font_size", 15);
            name.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect, LayoutPresetMode.Minsize, 4);
            AddChild(name);
        }

        if (corner.Length > 0)
        {
            var label = new Label { Text = corner, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, MouseFilter = MouseFilterEnum.Ignore };
            // Une somme en trois métaux tient encore dans la case.
            label.AddThemeFontSizeOverride("font_size", corner.Length > 6 ? 16 : 20);
            label.Tint(Inks.Text).AddThemeColorOverride("font_outline_color", Inks.Outline);
            label.AddThemeConstantOverride("outline_size", 8);
            label.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect, LayoutPresetMode.Minsize, 5);
            AddChild(label);
        }

        if (top.Length > 0)
        {
            var label = new Label { Text = top, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, MouseFilter = MouseFilterEnum.Ignore };
            label.AddThemeFontSizeOverride("font_size", 17);
            label.Tint(Inks.Text).AddThemeColorOverride("font_outline_color", Inks.Outline);
            label.AddThemeConstantOverride("outline_size", 8);
            label.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect, LayoutPresetMode.Minsize, 4);
            AddChild(label);
        }

        if (badge.Length > 0)
        {
            var mark = new Label { Text = badge, MouseFilter = MouseFilterEnum.Ignore };
            mark.AddThemeFontSizeOverride("font_size", 26);
            mark.Tint(Inks.Gold).AddThemeColorOverride("font_outline_color", Inks.Outline);
            mark.AddThemeConstantOverride("outline_size", 10);
            mark.SetAnchorsAndOffsetsPreset(LayoutPreset.TopLeft, LayoutPresetMode.Minsize, 6);
            AddChild(mark);
        }

        MouseEntered += () => Game.Instance.Audio.PlayUi(UiSound.Hover);
    }

    /// <summary>L'étoile d'une pièce faite de ses mains, en haut à gauche : d'or si elle est parfaite, d'argent si elle est belle.</summary>
    public void ShowStar(bool gold = true)
    {
        var star = new Control { CustomMinimumSize = new Vector2(20f, 20f), Position = new Vector2(5f, 5f), MouseFilter = MouseFilterEnum.Ignore };
        star.Draw += () => DrawStar(star, new Vector2(10f, 10f), 9f, gold ? Inks.Gold : new Color(0.78f, 0.84f, 0.92f));
        AddChild(star);
    }

    /// <summary>Une étoile à quatre branches, comme un éclat sur le métal.</summary>
    public static void DrawStar(CanvasItem on, Vector2 at, float size, Color color)
    {
        if (size < 1f)
        {
            return;
        }

        Vector2[] points = Enumerable.Range(0, 8).Select(i => at + (Vector2.Up.Rotated(i * Mathf.Pi / 4f) * size * (i % 2 == 0 ? 1f : 0.36f))).ToArray();
        on.DrawPolyline(points.Append(points[0]).ToArray(), Inks.Outline, 4f, true);
        on.DrawColoredPolygon(points, color);
    }

    /// <summary>Jauge d'usure, au bas de la case.</summary>
    public void ShowCondition(float left, Condition condition)
    {
        Color color = condition switch { Condition.Spent => new Color(0.86f, 0.27f, 0.24f), Condition.Worn => new Color(0.93f, 0.6f, 0.22f), _ => new Color(0.55f, 0.68f, 0.82f) };
        var gauge = new ColorRect { Color = new Color(0.02f, 0.03f, 0.06f, 0.85f), MouseFilter = MouseFilterEnum.Ignore };
        gauge.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomWide);
        gauge.OffsetLeft = 7f;
        gauge.OffsetRight = -7f;
        gauge.OffsetTop = -11f;
        gauge.OffsetBottom = -7f;
        var fill = new ColorRect { Color = color, AnchorRight = Mathf.Max(0.04f, left), AnchorBottom = 1f, MouseFilter = MouseFilterEnum.Ignore };
        gauge.AddChild(fill);
        AddChild(gauge);
    }

    /// <summary>Remplit une grille : une case par élément, et des cases vides pour garder l'allure d'un sac.
    /// <paramref name="empty"/> prépare chaque case vide (y déposer une pile).</summary>
    public static GridContainer Grid(IEnumerable<ItemSlot> slots, int columns, int minimum, float size = 76f, Action<ItemSlot>? empty = null)
    {
        var grid = new GridContainer { Columns = columns, SizeFlagsHorizontal = SizeFlags.ShrinkCenter };
        grid.AddThemeConstantOverride("h_separation", 8);
        grid.AddThemeConstantOverride("v_separation", 8);
        int count = 0;
        foreach (ItemSlot slot in slots)
        {
            grid.AddChild(slot);
            count++;
        }

        for (int total = Math.Max(minimum, (count + columns - 1) / columns * columns); count < total; count++)
        {
            var blank = new ItemSlot(null, string.Empty, size: size) { Disabled = true, FocusMode = FocusModeEnum.None };
            empty?.Invoke(blank);
            grid.AddChild(blank);
        }

        return grid;
    }
}

/// <summary>Textes communs aux fenêtres d'objets.</summary>
public static class ItemText
{
    public static string GearName(GearKind kind) => kind switch
    {
        GearKind.Hat => "CHAPEAU",
        GearKind.Necklace => "COLLIER",
        GearKind.Earring => "BOUCLE D'OREILLE",
        GearKind.Chest => "PLASTRON",
        GearKind.Gloves => "GANTS",
        GearKind.Belt => "CEINTURE",
        GearKind.Pants => "PANTALON",
        GearKind.Boots => "CHAUSSURES",
        _ => string.Empty,
    };

    /// <summary>À partir de ce rang, un objet se travaille ou se vend, et ne sert à rien en route.</summary>
    public const int MaterialKind = 30;

    /// <summary>
    /// Rang de rangement : ce qui se porte, ce qui s'utilise, ce qui se mange, puis ce qu'on travaille ou vend. Les
    /// quartiers et les noyaux, qui attendent quelqu'un d'autre, ferment la marche.
    /// </summary>
    public static int SortKind(ItemResource? item)
        => item is null ? 99
            : item.Gear != GearKind.None ? (int)item.Gear
            : item.CombatCard is not null ? 20
            : item.TeachesRecipe ? 22
            : item.ToUse().IsUsable ? 21
            : Butchery.SpeciesOf(item.Id) is not null || ManaCores.SpeciesOf(item.Id) is not null || ManaCores.PureSpeciesOf(item.Id) is not null ? 40
            : item.IsJunk ? 60
            : MaterialKind;

    /// <summary>« herb#2 » : tel objet, dans telle pile du sac.</summary>
    public static string PileKey(string id, int pile) => $"{id}#{pile}";

    /// <summary>L'objet et le rang de sa pile ; −1 si la clé ne le dit pas.</summary>
    public static (string Id, int Pile) ReadPile(string key)
    {
        int cut = key.IndexOf('#');
        return cut < 0 ? (key, -1) : (key[..cut], int.Parse(key[(cut + 1)..], System.Globalization.CultureInfo.InvariantCulture));
    }

    public static string Stats(GearStats s) => string.Join("  ·  ", new[]
    {
        s.MaxHp != 0 ? $"PV {s.MaxHp:+0;-0}" : null,
        s.Armor != 0 ? $"Armure {s.Armor:+0;-0}" : null,
        s.Power != 0 ? $"Dégâts {s.Power:+0;-0}" : null,
        s.DecisionPoints != 0 ? $"PD {s.DecisionPoints:+0;-0}" : null,
        s.Speed != 0 ? $"Vitesse {s.Speed:+0;-0} %" : null,
        s.BeltSlots != 0 ? $"Utilitaires {s.BeltSlots}" : null,
    }.OfType<string>());

    /// <summary>Ce qu'une pièce rare change au combat, en une phrase.</summary>
    public static string Knack(ItemResource item) => Knack(item.Knack, item.KnackAmount);

    private static string Knack(GearKnack knack, int amount) => knack switch
    {
        GearKnack.Stride => $"Après {Perks.StrideSteps} cases parcourues dans le tour, tes attaques font {amount} dégâts de plus",
        GearKnack.Ease => $"La première attaque après un changement d'arme coûte {amount} PD de moins",
        GearKnack.Spare => $"En fin de tour, chaque PD gardé donne {amount} de parade ({Perks.SpareLimit} PD au plus)",
        GearKnack.Grudge => $"Chaque carte de statut dans ta main ajoute {amount} dégâts à tes attaques",
        GearKnack.Thorns => $"Qui te blesse au corps à corps perd {amount} PV",
        GearKnack.Patience => $"Après un tour sans attaquer, ta première attaque fait {amount} dégâts de plus",
        GearKnack.Pact => $"1 PD de plus par tour, contre {amount} PV à chaque fois",
        GearKnack.Chase => $"Abattre un ennemi t'offre {amount} pas de plus",
        GearKnack.Rooted => $"On ne te repousse plus. Finir un tour sans avoir bougé te rend {amount} PV",
        GearKnack.Shell => $"Aucun coup ne te retire plus de {amount} % de ta vie",
        GearKnack.Press => $"Ton coup appuyé fait {amount} dégâts de plus",
        GearKnack.Spark => $"Ta première attaque de chaque tour envoie {amount} dégâts de foudre aux ennemis voisins de ta cible",
        _ => string.Empty,
    };

    /// <summary>Un bonus d'ensemble : les chiffres, puis ce qu'il change au combat.</summary>
    public static string SetBonus(GearSetBonusResource bonus)
        => string.Join("  ·  ", new[] { Stats(bonus.ToBonus().Stats), Knack(bonus.Knack, bonus.KnackAmount) }.Where(t => t.Length > 0));

    /// <summary>Nature de l'objet et ses effets chiffrés.</summary>
    public static string Kind(ItemResource item)
        => item.Gear != GearKind.None ? string.Join("  ·  ", new[] { item.IsRare ? $"{GearName(item.Gear)} RARE" : GearName(item.Gear), item.Level > 1 ? $"NIVEAU {item.Level}" : string.Empty, Knack(item), Stats(item.ToGear().Stats) }.Where(t => t.Length > 0))
            : item.CombatCard is { } card ? $"UTILITAIRE DE CEINTURE  ·  {card.Cost} PD  ·  {card.Describe()}"
            : item.Mends > 0f ? $"ENTRETIEN  ·  Solidité +{item.Mends * 100:0} %"
            : item.ToUse().IsUsable ? "CONSOMMABLE"
            : item.IsJunk ? "CAMELOTE"
            : "MATÉRIAU";

    public static string Weapon(WeaponResource weapon)
        => $"{(weapon.Slot == EquipSlot.OffHand ? "MAIN GAUCHE" : weapon.TwoHanded ? "ARME À DEUX MAINS" : "ARME")}{(weapon.Level > 1 ? $"  ·  NIVEAU {weapon.Level}" : string.Empty)}  ·  {weapon.Cards.Count} cartes"
            + (weapon.Power != 0 ? $"  ·  Dégâts {weapon.Power:+0;-0}" : string.Empty)
            + (weapon.SpellPower != 0 ? $"  ·  Magie {weapon.SpellPower:+0;-0}" : string.Empty)
            + (weapon.Block != 0 ? $"  ·  Parade {weapon.Block:+0;-0}" : string.Empty)
            + (weapon.CritChance != 0 ? $"  ·  Critique {weapon.CritChance} %" : string.Empty);

    public static string Profession(Profession profession) => profession switch
    {
        Simulation.Town.Profession.Woodcutter => "BÛCHERON",
        Simulation.Town.Profession.Miner => "MINEUR",
        Simulation.Town.Profession.Herbalist => "HERBORISTE",
        Simulation.Town.Profession.Blacksmith => "FORGERON",
        Simulation.Town.Profession.Sculptor => "SCULPTEUR",
        Simulation.Town.Profession.Alchemist => "ALCHIMISTE",
        Simulation.Town.Profession.Butcher => "BOUCHER",
        Simulation.Town.Profession.Cook => "CUISINIER",
        _ => "TANNEUR",
    };

    /// <summary>Un type d'arme, tel qu'il s'affiche.</summary>
    public static string Family(string family) => family switch
    {
        "sword" => "ÉPÉE",
        "axe" => "HACHE",
        "bow" => "ARC",
        "dagger" => "DAGUE",
        "fists" => "MAINS NUES",
        "lance" => "LANCE",
        "shield" => "BOUCLIER",
        "staff" => "BÂTON",
        "grimoire" => "GRIMOIRE",
        _ => family.ToUpperInvariant(),
    };

    /// <summary>Rang d'expertise dans un type d'arme.</summary>
    public static string Expertise(Simulation.Progression.ExpertiseRank rank) => rank switch
    {
        Simulation.Progression.ExpertiseRank.Novice => "DÉBUTANT",
        Simulation.Progression.ExpertiseRank.Initiate => "INITIÉ",
        Simulation.Progression.ExpertiseRank.Seasoned => "AGUERRI",
        Simulation.Progression.ExpertiseRank.Expert => "EXPERT",
        _ => "MAÎTRE",
    };

    /// <summary>L'expertise en une phrase : ce qu'elle donne, et comment en gagner.</summary>
    public static string Expertise(Simulation.Progression.WeaponExpertise held)
        => $"EXPERTISE {Family(held.Family)} : {Expertise(held.Rank)}  ·  {held.ExperiencedCards} CARTE{(held.ExperiencedCards > 1 ? "S" : string.Empty)} AU NIVEAU {Simulation.Progression.WeaponExpertise.ExperiencedLevel}  ·  PARADES ET ENCHAÎNEMENTS +{held.Bonus} % DE MARGE";

    /// <summary>Titre dans un métier.</summary>
    public static string Rank(CraftRank rank) => rank switch
    {
        CraftRank.Curious => "CURIEUX",
        CraftRank.Novice => "NOVICE",
        CraftRank.Apprentice => "APPRENTI",
        CraftRank.Journeyman => "COMPAGNON",
        CraftRank.Artisan => "ARTISAN",
        _ => "MAÎTRE",
    };

    public static Label Muted(string text, float width = 0f) => new()
    {
        Text = text,
        ThemeTypeVariation = "MutedLabel",
        AutowrapMode = TextServer.AutowrapMode.WordSmart,
        CustomMinimumSize = new Vector2(width, 0),
    };

    /// <summary>
    /// Un cadre dont la taille ne dépend pas de ce qu'il montre : une description plus longue défile, la fenêtre autour
    /// ne bouge pas (retour de l'auteur : la fenêtre du marchand grandissait et rétrécissait sous la souris).
    /// </summary>
    public static PanelContainer Steady(Control content, float height)
    {
        var panel = new PanelContainer { ThemeTypeVariation = "Row", CustomMinimumSize = new Vector2(0f, height) };
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.ShowNever, FollowFocus = true };
        content.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        content.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        scroll.AddChild(content);
        panel.AddChild(scroll);
        return panel;
    }

    public static Button Action(string text, Action pressed, bool enabled = true)
    {
        var button = new Button { Text = text, Disabled = !enabled, CustomMinimumSize = new Vector2(110, 0), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter }.WithGlyph();
        button.MouseEntered += () => Game.Instance.Audio.PlayUi(UiSound.Hover);
        button.Pressed += pressed;
        return button;
    }

    /// <summary>Vide un conteneur avant de le reconstruire (retrait immédiat : le focus suit le nouveau contenu).</summary>
    public static void Clear(Node container)
    {
        foreach (Node child in container.GetChildren())
        {
            container.RemoveChild(child);
            child.QueueFree();
        }
    }
}
