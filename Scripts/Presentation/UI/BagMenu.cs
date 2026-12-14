using System;
using System.Collections.Generic;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Simulation.Progression;

namespace Isekai.Presentation.UI;

/// <summary>Une arme possédée, telle que la montre le sac.</summary>
public sealed record BagWeapon(string Id, string Name, string Description, Texture2D? Icon, bool Equipped, bool IsOffHand);

/// <summary>
/// Le sac, ouvert en exploration (touche I) : tout ce que porte le héros, et l'utilisation des
/// consommables (nourriture contre la fatigue, potions, kit de campement, §7.1 et §7.8).
/// </summary>
/// <remarks>Comme les autres fenêtres, elle ne garde aucun état et se reconstruit après chaque action.</remarks>
public partial class BagMenu : CanvasLayer
{
    private Inventory _inventory = new();
    private IReadOnlyDictionary<string, ItemResource> _items = new Dictionary<string, ItemResource>();
    private Func<string, string?> _use = _ => null;
    private Func<string> _summary = () => string.Empty;
    private Func<IReadOnlyList<BagWeapon>> _weapons = () => Array.Empty<BagWeapon>();
    private Func<string, string> _equip = _ => string.Empty;
    private Func<string> _unequipOffHand = () => string.Empty;
    private VBoxContainer _list = null!;
    private Label _header = null!;
    private Label _message = null!;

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

        var window = new PanelContainer { ThemeTypeVariation = "SystemWindow", CustomMinimumSize = new Vector2(860, 700) };
        center.AddChild(window);

        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 12);
        window.AddChild(box);
        box.AddChild(new Label { Text = "[ SAC ]", ThemeTypeVariation = "HeaderLabel", HorizontalAlignment = HorizontalAlignment.Center });
        box.AddChild(new HSeparator());
        _header = new Label { ThemeTypeVariation = "NoticeLabel", HorizontalAlignment = HorizontalAlignment.Center };
        box.AddChild(_header);

        var scroll = new ScrollContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        _list = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _list.AddThemeConstantOverride("separation", 8);
        scroll.AddChild(_list);
        box.AddChild(scroll);

        _message = new Label { ThemeTypeVariation = "NoticeLabel", HorizontalAlignment = HorizontalAlignment.Center, Modulate = new Color(1f, 0.82f, 0.35f), AutowrapMode = TextServer.AutowrapMode.WordSmart };
        box.AddChild(_message);

        var close = new Button { Text = "FERMER", CustomMinimumSize = new Vector2(220, 0), FocusMode = Control.FocusModeEnum.None, SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter };
        close.Pressed += Close;
        box.AddChild(close);
    }

    public override void _UnhandledInput(InputEvent inputEvent)
    {
        if (Visible && (inputEvent.IsActionPressed(InputActions.Cancel) || inputEvent.IsActionPressed(InputActions.Bag)))
        {
            Close();
            GetViewport().SetInputAsHandled();
        }
    }

    /// <param name="inventory">Le sac.</param>
    /// <param name="items">Objets connus (nom, icône, effets).</param>
    /// <param name="use">Utilise un objet ; renvoie le message (null si refusé).</param>
    /// <param name="summary">Ligne d'état (PV, endurance, bourse).</param>
    /// <param name="weapons">Armes possédées.</param>
    /// <param name="equip">Porte une arme ; renvoie le message.</param>
    /// <param name="unequipOffHand">Range le bouclier ; renvoie le message.</param>
    public void Open(Inventory inventory, IReadOnlyDictionary<string, ItemResource> items, Func<string, string?> use, Func<string> summary, Func<IReadOnlyList<BagWeapon>> weapons, Func<string, string> equip, Func<string> unequipOffHand)
    {
        _weapons = weapons;
        _equip = equip;
        _unequipOffHand = unequipOffHand;
        _inventory = inventory;
        _items = items;
        _use = use;
        _summary = summary;
        _message.Text = string.Empty;
        Visible = true;
        Game.Instance.Audio.PlayUi(UiSound.Notice);
        Refresh();
    }

    private void Close()
    {
        if (!Visible)
        {
            return;
        }

        Game.Instance.Audio.PlayUi(UiSound.Cancel);
        Visible = false;
        Closed?.Invoke();
    }

    private void Refresh()
    {
        _header.Text = _summary();
        foreach (Node child in _list.GetChildren())
        {
            child.QueueFree();
        }

        BuildEquipment();
        _list.AddChild(new Label { Text = "OBJETS", ThemeTypeVariation = "MutedLabel" });
        if (_inventory.Items.Count == 0)
        {
            _list.AddChild(new Label { Text = "Ton sac est vide.", ThemeTypeVariation = "MutedLabel", HorizontalAlignment = HorizontalAlignment.Center });
            return;
        }

        foreach ((string id, int count) in _inventory.Items)
        {
            _items.TryGetValue(id, out ItemResource? item);
            var panel = new PanelContainer();
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 14);
            panel.AddChild(row);
            if (item?.Icon is { } icon)
            {
                row.AddChild(new TextureRect
                {
                    Texture = icon,
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                    CustomMinimumSize = new Vector2(48, 48),
                });
            }

            var texts = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, Alignment = BoxContainer.AlignmentMode.Center };
            texts.AddChild(new Label { Text = $"{item?.Name ?? id} ×{count}", ThemeTypeVariation = "NoticeLabel" });
            if (item is not null)
            {
                texts.AddChild(new Label { Text = item.Description, ThemeTypeVariation = "MutedLabel", AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(480, 0) });
            }

            row.AddChild(texts);
            if (item?.ToUse().IsUsable == true)
            {
                var use = new Button { Text = "UTILISER", FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(150, 0), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
                use.MouseEntered += () => Game.Instance.Audio.PlayUi(UiSound.Hover);
                use.Pressed += () =>
                {
                    string? result = _use(id);
                    Game.Instance.Audio.PlayUi(result is null ? UiSound.Error : UiSound.Confirm);
                    _message.Text = result ?? "Inutile pour l'instant.";
                    Refresh();
                };
                row.AddChild(use);
            }

            _list.AddChild(panel);
        }
    }

    /// <summary>Section « Équipement » : porter une autre arme (§7.1), ranger le bouclier.</summary>
    private void BuildEquipment()
    {
        IReadOnlyList<BagWeapon> weapons = _weapons();
        if (weapons.Count == 0)
        {
            return;
        }

        _list.AddChild(new Label { Text = "ÉQUIPEMENT  ·  changer d'arme rend « mortes » les cartes de l'autre jusqu'au prochain feu de camp", ThemeTypeVariation = "MutedLabel", AutowrapMode = TextServer.AutowrapMode.WordSmart });
        foreach (BagWeapon weapon in weapons)
        {
            var panel = new PanelContainer();
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 14);
            panel.AddChild(row);
            var texts = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, Alignment = BoxContainer.AlignmentMode.Center };
            texts.AddChild(new Label { Text = weapon.Name + (weapon.Equipped ? "   ·   PORTÉ" : string.Empty), ThemeTypeVariation = "NoticeLabel" });
            texts.AddChild(new Label { Text = weapon.Description, ThemeTypeVariation = "MutedLabel", AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(480, 0) });
            row.AddChild(texts);

            string label = weapon.Equipped ? (weapon.IsOffHand ? "RANGER" : string.Empty) : "PORTER";
            if (label.Length > 0)
            {
                var button = new Button { Text = label, FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(150, 0), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
                string id = weapon.Id;
                bool unequip = weapon.Equipped;
                button.Pressed += () =>
                {
                    Game.Instance.Audio.PlayUi(UiSound.Confirm);
                    _message.Text = unequip ? _unequipOffHand() : _equip(id);
                    Refresh();
                };
                row.AddChild(button);
            }

            _list.AddChild(panel);
        }

        _list.AddChild(new HSeparator());
    }
}
