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

    /// <summary>Rangement des piles du sac.</summary>
    BagLayout Layout { get; }

    IReadOnlyDictionary<string, ItemResource> Items { get; }

    IReadOnlyDictionary<string, WeaponResource> Weapons { get; }

    Outfit Outfit { get; }

    /// <summary>Ensembles d'armure du jeu.</summary>
    IReadOnlyList<GearSetResource> GearSets { get; }

    int HeroLevel { get; }

    Loadout Loadout { get; }

    UnitVisualResource HeroVisual { get; }

    IEnumerable<HeldItemResource> HeldItems { get; }

    /// <summary>La seconde arme, dans le dos.</summary>
    IEnumerable<HeldItemResource> StowedItems { get; }

    /// <summary>Ligne d'état (PV, endurance, bourse).</summary>
    string BagSummary { get; }

    /// <summary>Contenu de la bourse, en cuivre.</summary>
    int Copper { get; }

    /// <summary>Utilise un objet ; renvoie le message (null si refusé).</summary>
    string? UseItem(string itemId);

    string EquipWeapon(string weaponId);

    /// <summary>Prend une seconde arme dans la main gauche (héros ambidextre).</summary>
    string EquipLeft(string weaponId);

    string UnequipOffHand();

    /// <summary>Met une arme dans le dos, ou l'en retire.</summary>
    string StowWeapon(string weaponId);

    /// <summary>L'expertise du héros dans ce type d'arme.</summary>
    WeaponExpertise ExpertiseWith(string family);

    /// <summary>Ce qu'il manque à une arme de fortune pour passer à l'étape suivante ; vide si elle n'en a pas.</summary>
    string StageText(string weaponId);

    bool CanImprove(string weaponId);

    /// <summary>Améliore une arme de fortune ; renvoie le message (null si refusé).</summary>
    string? Improve(string weaponId);

    /// <summary>Solidité restante et solidité neuve d'une arme ou d'une pièce de tenue (0 : ne s'use pas).</summary>
    (int Left, int Full) SolidityOf(string id);

    Condition ConditionOf(string id);

    /// <summary>Forgée sans un faux coup par le héros : une étoile sur sa case.</summary>
    bool IsPerfect(string id);

    /// <summary>Un seul faux coup : une étoile d'argent.</summary>
    bool IsFine(string id);

    /// <summary>Poids d'un exemplaire, en kilos.</summary>
    double WeightOf(string itemId);

    /// <summary>Laisse des objets sur place ; renvoie le message (null si refusé).</summary>
    string? DropItem(string itemId, int count, int pile = -1);

    /// <summary>Le héros sait démanteler un quartier lui-même.</summary>
    bool CanDismantle(string itemId);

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
    private HBoxContainer _tools = null!;
    private VBoxContainer _detail = null!;
    private Label _header = null!;
    private PurseView _coins = null!;
    private Label _message = null!;

    /// <summary>« Combien ? », tant que le joueur n'a pas répondu.</summary>
    private AmountPicker? _asking;

    /// <summary>Case choisie : « item:id#pile », « weapon:id », « worn:emplacement » ou « belt:n ».</summary>
    private string _selected = string.Empty;

    public event Action? Closed;

    public bool IsOpen => Visible;

    /// <summary>Taille de la fenêtre : elle ne doit pas bouger quand on parcourt les objets.</summary>
    public Vector2 WindowSize => _window.Size;

    /// <summary>« Combien ? » tient en entier dans la fenêtre (contrôles automatiques).</summary>
    public bool QuestionFits => _asking is not null && _window.GetGlobalRect().Encloses(_asking.GetGlobalRect());

    private PanelContainer _window = null!;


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

        PanelContainer window = _window = new PanelContainer { ThemeTypeVariation = "SystemWindow", CustomMinimumSize = new Vector2(1300, 820) };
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
        _tools = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        _tools.AddThemeConstantOverride("separation", 10);
        side.AddChild(_tools);

        _detail = new VBoxContainer();
        _detail.AddThemeConstantOverride("separation", 6);
        side.AddChild(ItemText.Steady(_detail, 236f));

        _message = new Label { ThemeTypeVariation = "NoticeLabel", HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(0f, 30f) }.Tint(Inks.Gold);
        outer.AddChild(_message);
        var close = new Button { Text = "FERMER", CustomMinimumSize = new Vector2(220, 0), SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter }.WithGlyph();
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
        if (!Visible)
        {
            return;
        }

        bool leave = inputEvent.IsActionPressed(InputActions.Cancel);
        if (leave && _asking is not null)
        {
            // Échap ne fait d'abord qu'oublier la question.
            Refresh();
        }
        else if (leave || inputEvent.IsActionPressed(InputActions.Bag))
        {
            Close();
        }
        else if (inputEvent.IsActionPressed(InputActions.SortBag))
        {
            Sort();
        }
        else if (inputEvent.IsActionPressed(InputActions.StackPiles))
        {
            Stack();
        }
        else if (inputEvent.IsActionPressed(InputActions.SplitPile))
        {
            AskSplit(_selected);
        }
        else
        {
            return;
        }

        GetViewport().SetInputAsHandled();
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

    private ItemSlot Slot(string key, Texture2D? icon, string hint, string corner = "", string empty = "", string top = "")
    {
        var slot = new ItemSlot(icon, hint, corner, _selected == key, empty, top: top);
        slot.Pressed += () =>
        {
            Game.Instance.Audio.PlayUi(UiSound.Click);
            _selected = key;
            _message.Text = string.Empty;
            Refresh();
        };
        slot.GuiInput += input =>
        {
            if (input is InputEventMouseButton { ButtonIndex: MouseButton.Left, DoubleClick: true, ShiftPressed: false })
            {
                slot.AcceptEvent();
                Callable.From(() => Quick(key)).CallDeferred();
            }
        };
        return slot;
    }

    /// <summary>Ce que ferait un double clic sur l'objet choisi : porter, prendre en main, retirer.</summary>
    private Action? _quick;

    /// <summary>Double clic : l'action évidente, sans passer par le bouton (demandé par l'auteur, 29/12/2026).</summary>
    public void Quick(string key)
    {
        if (!Visible)
        {
            return;
        }

        _selected = key;
        Refresh();
        if (_quick is { } act)
        {
            act();
        }
        else
        {
            Game.Instance.Audio.PlayUi(UiSound.Click);
        }
    }

    /// <summary>Range par type, puis par nom.</summary>
    public void Sort()
    {
        _host.Layout.Piles(_host.Inventory);
        _host.Layout.Sort(id => ItemText.SortKind(_host.Items.GetValueOrDefault(id)), ItemName);
        _selected = string.Empty;
        After("Sac rangé : tenue, consommables, matériaux.", Sfx.Stow);
    }

    /// <summary>Réunit les piles de l'objet choisi, ou toutes si rien n'est choisi.</summary>
    public void Stack()
    {
        string? id = _selected.StartsWith("item:", StringComparison.Ordinal) ? ItemText.ReadPile(_selected[5..]).Id : null;
        _host.Layout.Piles(_host.Inventory);
        int gone = _host.Layout.Stack(id);
        _selected = id is null ? string.Empty : SlotKey(id);
        After(gone > 0 ? id is null ? "Piles réunies." : $"{ItemName(id)} : une seule pile." : "Rien à réunir.", Sfx.Stow);
    }

    /// <summary>Demande combien d'exemplaires mettre à part.</summary>
    private void AskSplit(string key)
    {
        if (!key.StartsWith("item:", StringComparison.Ordinal))
        {
            Game.Instance.Audio.PlayUi(UiSound.Error);
            _message.Text = "Choisis d'abord une pile.";
            return;
        }

        (string id, int pile) = ItemText.ReadPile(key[5..]);
        int count = _host.Layout.Piles(_host.Inventory).ElementAtOrDefault(pile)?.Count ?? 0;
        if (count < 2)
        {
            Game.Instance.Audio.PlayUi(UiSound.Error);
            _message.Text = "Il n'y a rien à séparer.";
            return;
        }

        _selected = key;
        Refresh();
        Ask(new AmountPicker("METTRE À PART", $"{ItemName(id)}  ·  séparer la pile", count - 1, count / 2, null, n =>
        {
            _host.Layout.Split(pile, n);
            After($"{ItemName(id)} : {n} mis à part.", Sfx.Stow);
        }, Refresh));
    }

    private void Ask(AmountPicker picker)
    {
        ItemText.Clear(_detail);
        _asking = picker;
        _detail.AddChild(picker);
    }

    /// <summary>Répond à la question posée (contrôles automatiques).</summary>
    public bool Answer(int count)
    {
        _asking?.Take(count);
        return _asking is null;
    }

    /// <summary>Case de la première pile de cet objet.</summary>
    private string SlotKey(string id) => $"item:{ItemText.PileKey(id, _host.Layout.Piles(_host.Inventory).ToList().FindIndex(p => p.ItemId == id))}";

    /// <summary>Choisit la première pile d'un objet, et la sépare si on le demande (contrôles automatiques).</summary>
    public void Pick(string id, bool split)
    {
        _selected = SlotKey(id);
        Refresh();
        if (split)
        {
            AskSplit(_selected);
        }
    }

    private string ItemName(string id) => _host.Items.GetValueOrDefault(id)?.Name ?? id;

    private void Refresh()
    {
        _asking = null;
        _header.Text = _host.BagSummary;
        _coins.Copper = _host.Copper;
        _preview?.Restyle(_host.HeroVisual);
        _preview?.Wear(_host.HeldItems, _host.StowedItems);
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
        return Worn(Slot($"worn:{worn}", item?.Icon, item?.Name ?? ItemText.GearName(kind), empty: ItemText.GearName(kind)), id);
    }

    /// <summary>Armes en main, ceinture, et un emplacement d'utilitaire par sacoche.</summary>
    private void BuildHandsAndBelt()
    {
        WeaponResource? Held(WeaponDefinition? weapon) => weapon is null ? null : _host.Weapons.GetValueOrDefault(weapon.Id);
        WeaponResource? main = Held(_host.Loadout.MainHand);
        WeaponResource? off = Held(_host.Loadout.OffHand);
        _hands.AddChild(Worn(Slot(main is null ? "main" : $"weapon:{main.Id}", main?.Icon, main?.Name ?? "Main droite", empty: "ARME"), main?.Id));
        _hands.AddChild(Worn(Slot(off is null ? "off" : $"weapon:{off.Id}", off?.Icon, off?.Name ?? "Main gauche", empty: "MAIN GAUCHE"), off?.Id));
        WeaponResource? back = Held(_host.Loadout.BackMain);
        _hands.AddChild(Worn(Slot(back is null ? "back" : $"weapon:{back.Id}", back?.Icon, back is null ? "Dans le dos : une seconde arme, qu'on sort d'une touche" : $"{back.Name} (dans le dos)", empty: "DANS LE DOS", top: back is null ? "" : "DOS"), back?.Id));
        if (Held(_host.Loadout.BackOff) is { } backOff)
        {
            _hands.AddChild(Worn(Slot($"weapon:{backOff.Id}", backOff.Icon, $"{backOff.Name} (dans le dos)", top: "DOS"), backOff.Id));
        }

        _hands.AddChild(new VSeparator());
        _hands.AddChild(WornSlotView(WornSlot.Belt));
        for (int i = 0; i < _host.Outfit.Belt.Count; i++)
        {
            ItemResource? item = _host.Outfit.Belt[i] is { } id ? _host.Items.GetValueOrDefault(id) : null;
            string count = item is null ? string.Empty : $"×{_host.Inventory.Count(item.Id)}";
            _hands.AddChild(Slot($"belt:{i}", item?.Icon, item?.Name ?? "Emplacement d'utilitaire : une carte de consommable en combat", count, "UTILITAIRE"));
        }
    }

    /// <summary>
    /// Une jauge fine au bas de la case, seulement quand la pièce a déjà souffert : un sac en bon état reste net.
    /// </summary>
    private ItemSlot Worn(ItemSlot slot, string? id)
    {
        if (id is not null && (_host.IsPerfect(id) || _host.IsFine(id)))
        {
            slot.ShowStar(_host.IsPerfect(id));
        }

        if (id is not null && _host.SolidityOf(id) is { Full: > 0 } solidity && solidity.Left < solidity.Full)
        {
            slot.ShowCondition((float)solidity.Left / solidity.Full, _host.ConditionOf(id));
        }

        return slot;
    }

    private string SolidityText(string id) => _host.SolidityOf(id) is { Full: > 0 } solidity
        ? $"{(_host.IsPerfect(id) ? "  ·  PIÈCE PARFAITE" : _host.IsFine(id) ? "  ·  BELLE PIÈCE" : string.Empty)}  ·  Solidité {solidity.Left}/{solidity.Full}{(_host.ConditionOf(id) switch { Condition.Spent => ", hors d'usage", Condition.Worn => ", usée", _ => string.Empty })}"
        : string.Empty;

    private void BuildBag()
    {
        _bag.AddChild(new SectionTitle("SAC"));
        IEnumerable<ItemSlot> items = _host.Layout.Piles(_host.Inventory).Select((pile, i) => PileSlot(pile, i));
        IEnumerable<ItemSlot> weapons = _host.Loadout.OwnedWeapons
            .Where(w => w != _host.Loadout.MainHand && w != _host.Loadout.OffHand && w != _host.Loadout.BackMain && w != _host.Loadout.BackOff)
            .Select(w => _host.Weapons.GetValueOrDefault(w.Id))
            .OfType<WeaponResource>()
            .Select(w => Worn(Slot($"weapon:{w.Id}", w.Icon, w.Name), w.Id));
        _bag.AddChild(ItemSlot.Grid(weapons.Concat(items), columns: 8, minimum: 24, empty: slot => AcceptPile(slot, int.MaxValue)));

        ItemText.Clear(_tools);
        foreach ((string text, string action, Action pressed) in new (string, string, Action)[]
        {
            ("RANGER PAR TYPE", InputActions.SortBag, Sort),
            ("RÉUNIR LES PILES", InputActions.StackPiles, Stack),
            ("SÉPARER", InputActions.SplitPile, () => AskSplit(_selected)),
        })
        {
            _tools.AddChild(ItemText.Action($"{text}  ({InputActions.KeyOf(action)})", pressed));
        }
    }

    private ItemSlot PileSlot(BagPile pile, int index)
    {
        ItemResource? item = _host.Items.GetValueOrDefault(pile.ItemId);
        string key = $"item:{ItemText.PileKey(pile.ItemId, index)}";
        ItemSlot slot = Slot(key, item?.Icon, item?.Name ?? pile.ItemId, pile.Count > 1 ? $"×{pile.Count}" : string.Empty);
        if (_host.IsPerfect(pile.ItemId) || _host.IsFine(pile.ItemId))
        {
            slot.ShowStar(_host.IsPerfect(pile.ItemId));
        }

        slot.GuiInput += input =>
        {
            // Maj + clic : couper la pile.
            if (input is InputEventMouseButton { ButtonIndex: MouseButton.Left, ShiftPressed: true } click)
            {
                slot.AcceptEvent();
                if (click.Pressed)
                {
                    Callable.From(() => AskSplit(key)).CallDeferred();
                }
            }
        };
        AcceptPile(slot, index, item?.Icon);
        return slot;
    }

    /// <summary>
    /// Glisser-déposer : une pile sur la même la rejoint, sur une autre échange leur place, sur une case vide va au bout.
    /// </summary>
    private void AcceptPile(ItemSlot slot, int index, Texture2D? icon = null)
        => slot.SetDragForwarding(
            Callable.From((Vector2 _) =>
            {
                if (icon is null)
                {
                    return default(Variant);
                }

                var held = new TextureRect { Texture = icon, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, Size = new Vector2(64, 64), Position = new Vector2(-32, -32), Modulate = new Color(1f, 1f, 1f, 0.85f) };
                var hand = new Control();
                hand.AddChild(held);
                slot.SetDragPreview(hand);
                return Variant.From(index);
            }),
            Callable.From((Vector2 _, Variant data) => data.VariantType == Variant.Type.Int && data.AsInt32() != index),
            Callable.From((Vector2 _, Variant data) =>
            {
                int from = data.AsInt32();
                // Différé : la case qui reçoit va être remplacée.
                Callable.From(() =>
                {
                    bool merged = _host.Layout.Drop(from, index);
                    _selected = string.Empty;
                    After(merged ? "Piles réunies." : string.Empty, Sfx.Stow);
                }).CallDeferred();
            }));

    /// <summary>Montre le détail d'une case (« worn:Hat », « item:… »), comme d'un survol.</summary>
    public void PointAt(string key)
    {
        _selected = key;
        Refresh();
    }

    private void BuildDetail()
    {
        _quick = null;
        string[] key = _selected.Split(':');
        string id = key.ElementAtOrDefault(1) ?? string.Empty;
        switch (key[0])
        {
            case "worn" when Enum.TryParse(id, out WornSlot worn) && _host.Outfit.Worn.TryGetValue(worn, out string? wornId) && _host.Items.TryGetValue(wornId, out ItemResource? piece):
                _quick = () =>
                {
                    _host.Outfit.Unequip(worn, _host.Inventory);
                    _host.OutfitChanged();
                    After($"Rangé : {piece.Name}.");
                };
                Describe(piece.Name, ItemText.Kind(piece) + SolidityText(wornId), piece.Description, ItemText.Action("RETIRER", _quick));
                ShowSet(piece);
                return;
            case "belt" when int.TryParse(id, out int index) && _host.Outfit.Belt.ElementAtOrDefault(index) is { } beltId && _host.Items.TryGetValue(beltId, out ItemResource? hung):
                Describe(hung.Name, ItemText.Kind(hung), "Accroché à la ceinture : jouable une fois par combat, sans prendre de place dans la main.", ItemText.Action("DÉCROCHER", _quick = () =>
                {
                    _host.Outfit.Detach(index);
                    After($"Décroché : {hung.Name}.");
                }));
                return;
            case "weapon" when _host.Weapons.TryGetValue(id, out WeaponResource? weapon):
                bool main = _host.Loadout.MainHand?.Id == id;
                bool off = _host.Loadout.OffHand?.Id == id;
                bool back = _host.Loadout.BackMain?.Id == id || _host.Loadout.BackOff?.Id == id;
                var actions = new List<Control>();
                if (main)
                {
                    actions.Add(new Label { Text = "EN MAIN", ThemeTypeVariation = "MutedLabel" });
                }
                else if (off)
                {
                    actions.Add(ItemText.Action("RANGER", _quick = () => After(_host.UnequipOffHand())));
                }
                else
                {
                    bool strong = weapon.Level <= _host.HeroLevel;
                    void Take() => After(_host.EquipWeapon(id), Sfx.Equip);
                    _quick = strong ? Take : null;
                    actions.Add(ItemText.Action(strong ? "PRENDRE EN MAIN" : $"NIVEAU {weapon.Level}", Take, strong));
                    if (_host.Loadout.FitsLeft(id))
                    {
                        actions.Add(ItemText.Action("DANS LA MAIN GAUCHE", () => After(_host.EquipLeft(id), Sfx.Equip), strong));
                    }

                    actions.Add(ItemText.Action(back ? "RETIRER DU DOS" : "METTRE DANS LE DOS", () => After(_host.StowWeapon(id), Sfx.Stow), back || (strong && _host.Loadout.MainHand is not null)));
                }

                string stage = _host.StageText(id);
                if (stage.Length > 0)
                {
                    actions.Add(ItemText.Action("AMÉLIORER", () =>
                    {
                        _selected = $"weapon:{weapon.NextStage!.Id}";
                        After(_host.Improve(id), Sfx.Craft);
                    }, _host.CanImprove(id)));
                }

                Describe(
                    weapon.Name,
                    $"{ItemText.Weapon(weapon)}{SolidityText(id)}\n{ItemText.Expertise(_host.ExpertiseWith(weapon.Family))}",
                    $"{weapon.Description} {(stage.Length > 0 ? stage : "Chaque arme garde son propre jeu de cartes.")}",
                    actions.ToArray());
                return;
            case "item" when ItemText.ReadPile(id) is var chosen && _host.Items.TryGetValue(chosen.Id, out ItemResource? item) && _host.Inventory.Count(chosen.Id) > 0:
                id = chosen.Id;
                double each = _host.WeightOf(id);
                int held = _host.Inventory.Count(id);
                Describe(item.Name, $"{ItemText.Kind(item)}  ·  {each:0.##} KG{(held > 1 ? $", {each * held:0.#} EN TOUT" : string.Empty)}", item.Description, ItemActions(item, chosen.Pile).ToArray());
                ShowSet(item);
                return;
            default:
                _detail.AddChild(ItemText.Muted("Double clic : porter ou retirer. Glisse pour ranger, Maj + clic pour séparer."));
                return;
        }
    }

    /// <summary>L'ensemble de cette pièce : ses pièces en images, celles qu'on porte allumées, et ses deux bonus.</summary>
    private void ShowSet(ItemResource item)
    {
        if (_host.GearSets.FirstOrDefault(s => s.Pieces.Any(p => p.Id == item.Id)) is not { } set)
        {
            return;
        }

        int worn = _host.Outfit.CountOf(set.ToSet());
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 6);
        foreach (ItemResource piece in set.Pieces)
        {
            row.AddChild(new ItemSlot(piece.Icon, piece.Name, size: 46f) { FocusMode = Control.FocusModeEnum.None, Modulate = _host.Outfit.Worn.Values.Contains(piece.Id) ? Colors.White : new Color(1f, 1f, 1f, 0.32f) });
        }

        var texts = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, Alignment = BoxContainer.AlignmentMode.Center };
        texts.AddThemeConstantOverride("separation", 0);
        foreach (GearSetBonusResource bonus in set.Bonuses)
        {
            Label line = ItemText.Muted($"{bonus.Pieces} pièces : {ItemText.SetBonus(bonus)}");
            line.Tint(worn >= bonus.Pieces ? Inks.Gold : Inks.Faded);
            texts.AddChild(line);
        }

        row.AddChild(new Control { CustomMinimumSize = new Vector2(8, 0) });
        row.AddChild(texts);
        _detail.AddChild(row);
    }

    private IEnumerable<Control> ItemActions(ItemResource item, int pile)
    {
        if (item.Gear != GearKind.None)
        {
            bool ready = _host.Outfit.CanWear(item.Id);
            void Wear()
            {
                _host.Outfit.Equip(item.Id, _host.Inventory);
                _host.OutfitChanged();
                After($"Tu portes : {item.Name}.");
            }

            _quick = ready ? Wear : null;
            yield return ItemText.Action(ready ? "PORTER" : $"NIVEAU {item.Level}", Wear, ready);
        }

        if (item.CombatCard is not null)
        {
            void Hang() => After(_host.Outfit.Attach(item.Id) ? $"{item.Name} : accroché à la ceinture." : null);
            _quick ??= _host.Outfit.Belt.Count > 0 ? Hang : null;
            yield return ItemText.Action("ACCROCHER", Hang, _host.Outfit.Belt.Count > 0);
        }

        if (item.ToUse().IsUsable || item.TeachesRecipe || item.Mends > 0f)
        {
            yield return ItemText.Action(item.TeachesRecipe ? "ÉTUDIER" : "UTILISER", () => After(_host.UseItem(item.Id), item.UseSound));
        }

        if (Isekai.Simulation.Town.Butchery.SpeciesOf(item.Id) is not null)
        {
            yield return ItemText.Action("DÉMANTELER", () => After(_host.Dismantle(item.Id), Sfx.HitDagger), _host.CanDismantle(item.Id));
        }

        yield return ItemText.Action("JETER", () =>
        {
            int count = _host.Layout.Piles(_host.Inventory).ElementAtOrDefault(pile)?.Count ?? 1;
            if (count > 1)
            {
                Ask(new AmountPicker("JETER", item.Name, count, count, null, n => Drop(item.Id, pile, n), Refresh));
            }
            else
            {
                Drop(item.Id, pile, 1);
            }
        });
    }

    private void Drop(string id, int pile, int count)
    {
        // Ce qu'on ne peut pas jeter ici reste dans sa pile : on ne l'entame qu'après.
        string? said = _host.DropItem(id, count, pile);
        After(said, Sfx.Stow);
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
