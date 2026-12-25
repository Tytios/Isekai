using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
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
    public ItemSlot(Texture2D? icon, string hint, string corner = "", bool selected = false, string emptyText = "", float size = 76f, string badge = "")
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
            label.AddThemeFontSizeOverride("font_size", 20);
            label.Tint(Inks.Text).AddThemeColorOverride("font_outline_color", Inks.Outline);
            label.AddThemeConstantOverride("outline_size", 8);
            label.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect, LayoutPresetMode.Minsize, 5);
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

    /// <summary>Remplit une grille : une case par élément, et des cases vides pour garder l'allure d'un sac.</summary>
    public static GridContainer Grid(IEnumerable<ItemSlot> slots, int columns, int minimum, float size = 76f)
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
            grid.AddChild(new ItemSlot(null, string.Empty, size: size) { Disabled = true, FocusMode = FocusModeEnum.None });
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
        GearKind.Earring => "BOUCLE OREILLE",
        GearKind.Chest => "PLASTRON",
        GearKind.Gloves => "GANTS",
        GearKind.Belt => "CEINTURE",
        GearKind.Pants => "PANTALON",
        GearKind.Boots => "CHAUSSURES",
        _ => string.Empty,
    };

    public static string Stats(GearStats s) => string.Join("  ·  ", new[]
    {
        s.MaxHp != 0 ? $"PV {s.MaxHp:+0;-0}" : null,
        s.Armor != 0 ? $"Armure {s.Armor:+0;-0}" : null,
        s.Power != 0 ? $"Dégâts {s.Power:+0;-0}" : null,
        s.DecisionPoints != 0 ? $"PD {s.DecisionPoints:+0;-0}" : null,
        s.Speed != 0 ? $"Vitesse {s.Speed:+0;-0} %" : null,
        s.BeltSlots != 0 ? $"Utilitaires {s.BeltSlots}" : null,
    }.OfType<string>());

    /// <summary>Nature de l'objet et ses effets chiffrés.</summary>
    public static string Kind(ItemResource item)
        => item.Gear != GearKind.None ? $"{GearName(item.Gear)}  ·  {Stats(item.ToGear().Stats)}"
            : item.CombatCard is { } card ? $"UTILITAIRE DE CEINTURE  ·  {card.Cost} PD  ·  {card.Describe()}"
            : item.ToUse().IsUsable ? "CONSOMMABLE"
            : "MATÉRIAU";

    public static string Weapon(WeaponResource weapon)
        => $"{(weapon.Slot == EquipSlot.OffHand ? "MAIN GAUCHE" : weapon.TwoHanded ? "ARME À DEUX MAINS" : "ARME")}  ·  {weapon.Cards.Count} cartes"
            + (weapon.Power != 0 ? $"  ·  Dégâts {weapon.Power:+0;-0}" : string.Empty)
            + (weapon.SpellPower != 0 ? $"  ·  Magie {weapon.SpellPower:+0;-0}" : string.Empty)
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

    public static Button Action(string text, Action pressed, bool enabled = true)
    {
        var button = new Button { Text = text, Disabled = !enabled, CustomMinimumSize = new Vector2(150, 0), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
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
