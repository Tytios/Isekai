using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Simulation.Progression;

namespace Isekai.Presentation.UI;

/// <summary>Ce dont le sac a besoin (fourni par le contrôleur du monde).</summary>
public interface IBagHost
{
    Inventory Inventory { get; }

    IReadOnlyDictionary<string, ItemResource> Items { get; }

    IReadOnlyDictionary<string, WeaponResource> Weapons { get; }

    Outfit Outfit { get; }

    Loadout Loadout { get; }

    UnitVisualResource HeroVisual { get; }

    IEnumerable<HeldItemResource> HeldItems { get; }

    /// <summary>Ligne d'état (PV, endurance, bourse).</summary>
    string BagSummary { get; }

    /// <summary>Contenu de la bourse, en cuivre.</summary>
    int Copper { get; }

    /// <summary>Utilise un objet ; renvoie le message (null si refusé).</summary>
    string? UseItem(string itemId);

    string EquipWeapon(string weaponId);

    string UnequipOffHand();

    /// <summary>Poids d'un exemplaire, en kilos.</summary>
    double WeightOf(string itemId);

    /// <summary>Laisse des objets sur place ; renvoie le message (null si refusé).</summary>
    string? DropItem(string itemId, int count);

    /// <summary>Le héros sait démanteler un quartier lui-même.</summary>
    bool CanDismantle { get; }

    string? Dismantle(string itemId);

    /// <summary>La tenue a changé (PV maximum, vitesse).</summary>
    void OutfitChanged();
}

/// <summary>
/// Le sac et l'équipement, ouverts en exploration (touche I) : le héros en pied entouré de ce
/// qu'il porte, la ceinture et ses utilitaires (une carte de combat chacun), et tout le contenu du
/// sac en icônes. On choisit une case, son détail et ses actions s'affichent dessous.
/// </summary>
/// <remarks>Comme les autres fenêtres, elle ne garde que la case choisie et se reconstruit après chaque action.</remarks>
public partial class BagMenu : CanvasLayer
{
    private static readonly WornSlot[] LeftSlots = { WornSlot.Hat, WornSlot.LeftEar, WornSlot.Chest, WornSlot.Pants };
    private static readonly WornSlot[] RightSlots = { WornSlot.Necklace, WornSlot.RightEar, WornSlot.Gloves, WornSlot.Boots };

    private IBagHost _host = null!;
    private HeroPreview? _preview;
    private VBoxContainer _left = null!;
    private VBoxContainer _right = null!;
    private CenterContainer _portrait = null!;
    private HBoxContainer _hands = null!;
    private Label _stats = null!;
    private VBoxContainer _bag = null!;
    private VBoxContainer _detail = null!;
    private Label _header = null!;
    private PurseView _coins = null!;
    private Label _message = null!;

    /// <summary>Case choisie : « item:id », « weapon:id », « worn:emplacement » ou « belt:n ».</summary>
    private string _selected = string.Empty;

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

        var window = new PanelContainer { ThemeTypeVariation = "SystemWindow", CustomMinimumSize = new Vector2(1300, 820) };
        center.AddChild(window);

        var outer = new VBoxContainer();
        outer.AddThemeConstantOverride("separation", 10);
        window.AddChild(outer);
        outer.AddChild(new MenuBanner("banner_equipment", "ÉQUIPEMENT ET SAC", 96f, 0.5f));
        _header = new Label { ThemeTypeVariation = "NoticeLabel", HorizontalAlignment = HorizontalAlignment.Center };
        outer.AddChild(_header);
        _coins = new PurseView();
        outer.AddChild(_coins);

        var columns = new HBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        columns.AddThemeConstantOverride("separation", 28);
        outer.AddChild(columns);

        // Le héros, entre ses deux colonnes d'emplacements.
        var body = new VBoxContainer();
        body.AddThemeConstantOverride("separation", 10);
        columns.AddChild(body);
        var figure = new HBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        figure.AddThemeConstantOverride("separation", 8);
        body.AddChild(figure);
        _left = SlotColumn();
        _right = SlotColumn();
        _portrait = new CenterContainer { CustomMinimumSize = new Vector2(280, 360) };
        figure.AddChild(_left);
        figure.AddChild(_portrait);
        figure.AddChild(_right);
        _hands = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        _hands.AddThemeConstantOverride("separation", 8);
        body.AddChild(_hands);
        _stats = new Label { ThemeTypeVariation = "MutedLabel", HorizontalAlignment = HorizontalAlignment.Center };
        body.AddChild(_stats);

        var side = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        side.AddThemeConstantOverride("separation", 10);
        columns.AddChild(side);
        var scroll = new ScrollContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true };
        _bag = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _bag.AddThemeConstantOverride("separation", 8);
        scroll.AddChild(_bag);
        side.AddChild(scroll);

        var panel = new PanelContainer { ThemeTypeVariation = "Row", CustomMinimumSize = new Vector2(0, 150) };
        _detail = new VBoxContainer();
        _detail.AddThemeConstantOverride("separation", 6);
        panel.AddChild(_detail);
        side.AddChild(panel);

        _message = new Label { ThemeTypeVariation = "NoticeLabel", HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart }.Tint(Inks.Gold);
        outer.AddChild(_message);
        var close = new Button { Text = "FERMER", CustomMinimumSize = new Vector2(220, 0), SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter };
        close.Pressed += Close;
        outer.AddChild(close);
        WindowDressing.Dress(window);
        AddChild(new MenuFocus(window));
    }

    private static VBoxContainer SlotColumn()
    {
        var column = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        column.AddThemeConstantOverride("separation", 10);
        return column;
    }

    public override void _UnhandledInput(InputEvent inputEvent)
    {
        if (Visible && (inputEvent.IsActionPressed(InputActions.Cancel) || inputEvent.IsActionPressed(InputActions.Bag)))
        {
            Close();
            GetViewport().SetInputAsHandled();
        }
    }

    public void Open(IBagHost host)
    {
        _host = host;
        _message.Text = string.Empty;
        _selected = string.Empty;
        Visible = true;
        if (_preview is null)
        {
            // Le modèle n'existe que le temps de la fenêtre : rien à animer ni à garder ensuite.
            _preview = new HeroPreview(host.HeroVisual) { CustomMinimumSize = new Vector2(280, 360) };
            _portrait.AddChild(_preview);
        }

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
        _preview?.QueueFree();
        _preview = null;
        Closed?.Invoke();
    }

    /// <summary>Après une action : message, son, et la fenêtre se reconstruit.</summary>
    private void After(string? message, Sfx sound = Sfx.Equip)
    {
        if (message is null)
        {
            Game.Instance.Audio.PlayUi(UiSound.Error);
        }
        else
        {
            Game.Instance.Audio.Play(sound);
        }

        _message.Text = message ?? "Inutile pour l'instant.";
        Refresh();
    }

    private ItemSlot Slot(string key, Texture2D? icon, string hint, string corner = "", string empty = "")
    {
        var slot = new ItemSlot(icon, hint, corner, _selected == key, empty);
        slot.Pressed += () =>
        {
            Game.Instance.Audio.PlayUi(UiSound.Click);
            _selected = key;
            _message.Text = string.Empty;
            Refresh();
        };
        return slot;
    }

    private void Refresh()
    {
        _header.Text = _host.BagSummary;
        _coins.Copper = _host.Copper;
        _preview?.Wear(_host.HeldItems);
        ItemText.Clear(_left);
        ItemText.Clear(_right);
        ItemText.Clear(_hands);
        ItemText.Clear(_bag);
        ItemText.Clear(_detail);

        foreach ((VBoxContainer column, WornSlot[] slots) in new[] { (_left, LeftSlots), (_right, RightSlots) })
        {
            foreach (WornSlot worn in slots)
            {
                column.AddChild(WornSlotView(worn));
            }
        }

        BuildHandsAndBelt();
        string stats = ItemText.Stats(_host.Outfit.Stats with { BeltSlots = 0 });
        _stats.Text = stats.Length > 0 ? $"TENUE :  {stats}" : "TENUE :  aucun bonus";
        BuildBag();
        BuildDetail();
    }

    private ItemSlot WornSlotView(WornSlot worn)
    {
        GearKind kind = Enum.GetValues<GearKind>().First(k => Outfit.SlotsFor(k).Contains(worn));
        ItemResource? item = _host.Outfit.Worn.TryGetValue(worn, out string? id) ? _host.Items.GetValueOrDefault(id) : null;
        return Slot($"worn:{worn}", item?.Icon, item?.Name ?? ItemText.GearName(kind), empty: ItemText.GearName(kind));
    }

    /// <summary>Armes en main, ceinture, et un emplacement d'utilitaire par sacoche.</summary>
    private void BuildHandsAndBelt()
    {
        WeaponResource? Held(WeaponDefinition? weapon) => weapon is null ? null : _host.Weapons.GetValueOrDefault(weapon.Id);
        WeaponResource? main = Held(_host.Loadout.MainHand);
        WeaponResource? off = Held(_host.Loadout.OffHand);
        _hands.AddChild(Slot(main is null ? "main" : $"weapon:{main.Id}", main?.Icon, main?.Name ?? "Main droite", empty: "ARME"));
        _hands.AddChild(Slot(off is null ? "off" : $"weapon:{off.Id}", off?.Icon, off?.Name ?? "Main gauche", empty: "MAIN GAUCHE"));
        _hands.AddChild(new VSeparator());
        _hands.AddChild(WornSlotView(WornSlot.Belt));
        for (int i = 0; i < _host.Outfit.Belt.Count; i++)
        {
            ItemResource? item = _host.Outfit.Belt[i] is { } id ? _host.Items.GetValueOrDefault(id) : null;
            string count = item is null ? string.Empty : $"×{_host.Inventory.Count(item.Id)}";
            _hands.AddChild(Slot($"belt:{i}", item?.Icon, item?.Name ?? "Emplacement d'utilitaire : une carte de consommable en combat", count, "UTILITAIRE"));
        }
    }

    private void BuildBag()
    {
        _bag.AddChild(new SectionTitle("SAC"));
        IEnumerable<ItemSlot> items = _host.Inventory.Items
            .Select(kv => (Item: _host.Items.GetValueOrDefault(kv.Key), Id: kv.Key, Count: kv.Value))
            .OrderBy(e => e.Item is null ? 9 : e.Item.Gear != GearKind.None ? 0 : e.Item.CombatCard is not null || e.Item.ToUse().IsUsable ? 1 : 2)
            .Select(e => Slot($"item:{e.Id}", e.Item?.Icon, e.Item?.Name ?? e.Id, e.Count > 1 ? $"×{e.Count}" : string.Empty));
        IEnumerable<ItemSlot> weapons = _host.Loadout.OwnedWeapons
            .Where(w => w != _host.Loadout.MainHand && w != _host.Loadout.OffHand)
            .Select(w => _host.Weapons.GetValueOrDefault(w.Id))
            .OfType<WeaponResource>()
            .Select(w => Slot($"weapon:{w.Id}", w.Icon, w.Name));
        _bag.AddChild(ItemSlot.Grid(weapons.Concat(items), columns: 8, minimum: 32));
    }

    private void BuildDetail()
    {
        string[] key = _selected.Split(':');
        string id = key.ElementAtOrDefault(1) ?? string.Empty;
        switch (key[0])
        {
            case "worn" when Enum.TryParse(id, out WornSlot worn) && _host.Outfit.Worn.TryGetValue(worn, out string? wornId) && _host.Items.TryGetValue(wornId, out ItemResource? piece):
                Describe(piece.Name, ItemText.Kind(piece), piece.Description, ItemText.Action("RETIRER", () =>
                {
                    _host.Outfit.Unequip(worn, _host.Inventory);
                    _host.OutfitChanged();
                    After($"Rangé : {piece.Name}.");
                }));
                return;
            case "belt" when int.TryParse(id, out int index) && _host.Outfit.Belt.ElementAtOrDefault(index) is { } beltId && _host.Items.TryGetValue(beltId, out ItemResource? hung):
                Describe(hung.Name, ItemText.Kind(hung), "Accroché à la ceinture : jouable une fois par combat, sans prendre de place dans la main.", ItemText.Action("DÉCROCHER", () =>
                {
                    _host.Outfit.Detach(index);
                    After($"Décroché : {hung.Name}.");
                }));
                return;
            case "weapon" when _host.Weapons.TryGetValue(id, out WeaponResource? weapon):
                bool main = _host.Loadout.MainHand?.Id == id;
                bool off = _host.Loadout.OffHand?.Id == id;
                Describe(
                    weapon.Name,
                    ItemText.Weapon(weapon),
                    $"{weapon.Description} Changer d'arme rend « mortes » les cartes de l'autre jusqu'au prochain feu de camp.",
                    main ? new Label { Text = "EN MAIN", ThemeTypeVariation = "MutedLabel" }
                        : off ? ItemText.Action("RANGER", () => After(_host.UnequipOffHand()))
                        : ItemText.Action("PORTER", () => After(_host.EquipWeapon(id))));
                return;
            case "item" when _host.Items.TryGetValue(id, out ItemResource? item) && _host.Inventory.Count(id) > 0:
                double each = _host.WeightOf(id);
                int held = _host.Inventory.Count(id);
                Describe(item.Name, $"{ItemText.Kind(item)}  ·  {each:0.##} KG{(held > 1 ? $", {each * held:0.#} EN TOUT" : string.Empty)}", item.Description, ItemActions(item).ToArray());
                return;
            default:
                _detail.AddChild(ItemText.Muted("Choisis une case pour voir l'objet et ce que tu peux en faire. Les utilitaires accrochés à la ceinture deviennent des cartes en combat : leur nombre dépend de ta ceinture."));
                return;
        }
    }

    private IEnumerable<Control> ItemActions(ItemResource item)
    {
        if (item.Gear != GearKind.None)
        {
            yield return ItemText.Action("PORTER", () =>
            {
                _host.Outfit.Equip(item.Id, _host.Inventory);
                _host.OutfitChanged();
                After($"Tu portes : {item.Name}.");
            });
        }

        if (item.CombatCard is not null)
        {
            yield return ItemText.Action("ACCROCHER", () => After(_host.Outfit.Attach(item.Id) ? $"{item.Name} : accroché à la ceinture." : null), _host.Outfit.Belt.Count > 0);
        }

        if (item.ToUse().IsUsable || item.TeachesRecipe)
        {
            yield return ItemText.Action(item.TeachesRecipe ? "ÉTUDIER" : "UTILISER", () => After(_host.UseItem(item.Id), item.TeachesRecipe ? Sfx.Page : Sfx.Drink));
        }

        if (Isekai.Simulation.Town.Butchery.SpeciesOf(item.Id) is not null)
        {
            yield return ItemText.Action("DÉMANTELER", () => After(_host.Dismantle(item.Id), Sfx.HitDagger), _host.CanDismantle);
        }

        yield return ItemText.Action("JETER", () => After(_host.DropItem(item.Id, 1), Sfx.Stow));
        if (_host.Inventory.Count(item.Id) > 1)
        {
            yield return ItemText.Action("TOUT JETER", () => After(_host.DropItem(item.Id, int.MaxValue), Sfx.Stow));
        }
    }

    private void Describe(string name, string kind, string text, params Control[] actions)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 10);
        row.AddChild(new Label { Text = name.ToUpperInvariant(), ThemeTypeVariation = "NoticeLabel", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
        foreach (Control action in actions)
        {
            row.AddChild(action);
        }

        _detail.AddChild(row);
        Label facts = ItemText.Muted(kind);
        facts.Tint(Inks.Gold);
        _detail.AddChild(facts);
        _detail.AddChild(ItemText.Muted(text));
    }
}
