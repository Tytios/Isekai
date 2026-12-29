using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Simulation.Progression;

namespace Isekai.Presentation.UI;

/// <summary>Ce dont le coffre a besoin (fourni par le contrôleur du monde).</summary>
public interface IChestHost : IBagHost
{
    Stash Chest { get; }

    /// <summary>Quelque chose a changé de place : la tenue, la charge et la sauvegarde suivent.</summary>
    void ChestChanged(string itemId);
}

/// <summary>
/// Le coffre de la maison : le coffre à gauche, le sac à droite. Un clic fait passer la pile de l'autre côté ;
/// Maj + clic demande combien. Rien ne s'y paie et tout se reprend : on ne demande donc aucune confirmation.
/// </summary>
public partial class ChestMenu : MenuWindow
{
    private const int Columns = 7;

    private IChestHost _host = null!;
    private VBoxContainer _content = null!;
    private Label _detail = null!;
    private VBoxContainer _asked = null!;
    private AmountPicker? _asking;
    private string _pointed = string.Empty;

    public override void _Ready()
    {
        SetUp("banner_village", "TON COFFRE", string.Empty, new Vector2(1300, 820));
        _content = new VBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        _content.AddThemeConstantOverride("separation", 10);
        Box.AddChild(_content);
        _asked = new VBoxContainer { CustomMinimumSize = new Vector2(0, 118) };
        Box.AddChild(_asked);
    }

    public void Open(IChestHost host)
    {
        _host = host;
        _pointed = string.Empty;
        Refresh(host.Chest.IsEmpty ? "Il sent encore la cire et la laine. Il n'attend que tes affaires." : string.Empty);
        Show(Sfx.Stow);
    }

    public override void _UnhandledInput(InputEvent inputEvent)
    {
        if (!Visible)
        {
            return;
        }

        if (_asking is not null && inputEvent.IsActionPressed(InputActions.Cancel))
        {
            Refresh(string.Empty);
        }
        else if (inputEvent.IsActionPressed(InputActions.SortBag))
        {
            Sort();
        }
        else if (inputEvent.IsActionPressed(InputActions.StackPiles))
        {
            _host.Chest.Layout.Piles(_host.Chest.Items);
            _host.Layout.Piles(_host.Inventory);
            Refresh(_host.Chest.Layout.Stack() + _host.Layout.Stack() > 0 ? "Piles réunies." : "Rien à réunir.");
        }
        else if (inputEvent.IsActionPressed(InputActions.SplitPile))
        {
            Ask(_pointed);
        }
        else
        {
            base._UnhandledInput(inputEvent);
            return;
        }

        GetViewport().SetInputAsHandled();
    }

    /// <summary>Range les deux côtés par type.</summary>
    public void Sort()
    {
        foreach ((BagLayout layout, Inventory items) in new[] { (_host.Chest.Layout, _host.Chest.Items), (_host.Layout, _host.Inventory) })
        {
            layout.Piles(items);
            layout.Sort(id => ItemText.SortKind(_host.Items.GetValueOrDefault(id)), ItemName);
        }

        Refresh("Coffre et sac rangés par type.");
    }

    /// <summary>Dépose d'un coup tout ce qui se travaille ou se vend.</summary>
    public void StoreMaterials()
    {
        int moved = 0;
        for (int i = _host.Layout.Piles(_host.Inventory).Count - 1; i >= 0; i--)
        {
            BagPile pile = _host.Layout.Piles(_host.Inventory)[i];
            if (ItemText.SortKind(_host.Items.GetValueOrDefault(pile.ItemId)) >= ItemText.MaterialKind)
            {
                moved += _host.Chest.Store(_host.Inventory, _host.Layout, i, pile.Count);
                _host.ChestChanged(pile.ItemId);
            }
        }

        Refresh(moved > 0 ? $"{moved} matériaux déposés." : "Aucun matériau dans le sac.");
    }

    /// <summary>Fait passer une case de l'autre côté : « in:item#pile », « out:item#pile », « inw:arme » ou « outw:arme ».</summary>
    /// <param name="key">La case.</param>
    /// <param name="count">Combien ; par défaut, toute la pile.</param>
    public bool Move(string key, int count = int.MaxValue)
    {
        string kind = key[..key.IndexOf(':')], id = key[(key.IndexOf(':') + 1)..];
        bool done;
        string name;
        if (kind is "inw" or "outw")
        {
            name = _host.Weapons.GetValueOrDefault(id)?.Name ?? id;
            done = kind == "inw" ? _host.Chest.StoreWeapon(_host.Loadout, id) : _host.Chest.TakeWeapon(_host.Loadout, id);
            Refresh(done ? $"{name} : {(kind == "inw" ? "au coffre" : "dans ton sac")}." : kind == "inw" ? "Celle-ci est dans ta main : range-la d'abord." : "Tu en portes déjà une.");
        }
        else
        {
            (string item, int pile) = ItemText.ReadPile(id);
            name = ItemName(item);
            int moved = kind == "in" ? _host.Chest.Store(_host.Inventory, _host.Layout, pile, count) : _host.Chest.Take(_host.Inventory, _host.Layout, pile, count);
            done = moved > 0;
            _host.ChestChanged(item);
            Refresh(done ? $"{name}{(moved > 1 ? $" ×{moved}" : string.Empty)} : {(kind == "in" ? "au coffre" : "dans ton sac")}." : string.Empty);
        }

        Game.Instance.Audio.Play(done ? Sfx.Stow : Sfx.Page);
        return done;
    }

    /// <summary>Demande combien d'exemplaires font le voyage.</summary>
    private void Ask(string key)
    {
        if (!key.StartsWith("in:", StringComparison.Ordinal) && !key.StartsWith("out:", StringComparison.Ordinal))
        {
            return;
        }

        bool storing = key.StartsWith("in:", StringComparison.Ordinal);
        (string id, int pile) = ItemText.ReadPile(key[(key.IndexOf(':') + 1)..]);
        IReadOnlyList<BagPile> piles = storing ? _host.Layout.Piles(_host.Inventory) : _host.Chest.Layout.Piles(_host.Chest.Items);
        int count = piles.ElementAtOrDefault(pile)?.Count ?? 0;
        if (count < 2)
        {
            if (count == 1)
            {
                Move(key);
            }

            return;
        }

        ItemText.Clear(_asked);
        _asking = new AmountPicker(storing ? "DÉPOSER" : "REPRENDRE", ItemName(id), count, count, null, n => Move(key, n), () => Refresh(string.Empty));
        _asked.AddChild(_asking);
    }

    private string ItemName(string id) => _host.Items.GetValueOrDefault(id)?.Name ?? id;

    private void Refresh(string message)
    {
        _asking = null;
        ItemText.Clear(_content);
        ItemText.Clear(_asked);
        Label summary = Line(_host.BagSummary, "NoticeLabel", HorizontalAlignment.Center);
        _content.AddChild(summary);
        var sides = new HBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill, Alignment = BoxContainer.AlignmentMode.Center };
        sides.AddThemeConstantOverride("separation", 26);
        _content.AddChild(sides);
        string press = InputActions.OnPad ? string.Empty : "  ·  CLIC : REPRENDRE";
        sides.AddChild(Side("COFFRE" + press, _host.Chest.Weapons.Select(w => WeaponSlot($"outw:{w}", w, true))
            .Concat(_host.Chest.Layout.Piles(_host.Chest.Items).Select((p, i) => PileSlot($"out:{ItemText.PileKey(p.ItemId, i)}", p)))));
        press = InputActions.OnPad ? string.Empty : "  ·  CLIC : DÉPOSER";
        sides.AddChild(Side("TON SAC" + press, _host.Loadout.OwnedWeapons.Select(w => WeaponSlot($"inw:{w.Id}", w.Id, w != _host.Loadout.MainHand && w != _host.Loadout.OffHand))
            .Concat(_host.Layout.Piles(_host.Inventory).Select((p, i) => PileSlot($"in:{ItemText.PileKey(p.ItemId, i)}", p)))));

        var tools = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        tools.AddThemeConstantOverride("separation", 10);
        tools.AddChild(ItemText.Action("DÉPOSER LES MATÉRIAUX", StoreMaterials));
        tools.AddChild(ItemText.Action($"RANGER PAR TYPE  ({InputActions.KeyOf(InputActions.SortBag)})", Sort));
        _content.AddChild(tools);

        _detail = Line(message, "NoticeLabel", HorizontalAlignment.Center);
        _detail.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        // Trois lignes, toujours : la fenêtre ne bouge pas quand on passe d'un objet à l'autre.
        _detail.CustomMinimumSize = new Vector2(0f, 84f);
        _detail.MaxLinesVisible = 3;
        _detail.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        _asked.AddChild(_detail);
        Label help = Line(InputActions.OnPad
            ? $"{InputActions.KeyOf(InputActions.SplitPile)} : choisir combien."
            : $"Maj + clic, ou {InputActions.KeyOf(InputActions.SplitPile)} : choisir combien. Ce qui dort ici ne pèse rien, mais ne sert ni aux recettes ni aux quêtes.", align: HorizontalAlignment.Center);
        _asked.AddChild(help);
    }

    private static Control Side(string title, IEnumerable<ItemSlot> slots)
    {
        var column = new VBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        column.AddThemeConstantOverride("separation", 8);
        column.AddChild(new SectionTitle(title));
        var scroll = new ScrollContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true, CustomMinimumSize = new Vector2(596, 330) };
        scroll.AddChild(ItemSlot.Grid(slots, Columns, minimum: Columns * 5));
        column.AddChild(scroll);
        return column;
    }

    private ItemSlot PileSlot(string key, BagPile pile)
    {
        ItemResource? item = _host.Items.GetValueOrDefault(pile.ItemId);
        return Wire(key, new ItemSlot(item?.Icon, string.Empty, pile.Count > 1 ? $"×{pile.Count}" : string.Empty, false), () => $"{item?.Name ?? pile.ItemId}\n{item?.Description}");
    }

    private ItemSlot WeaponSlot(string key, string id, bool free)
    {
        WeaponResource? weapon = _host.Weapons.GetValueOrDefault(id);
        var slot = new ItemSlot(weapon?.Icon, string.Empty, string.Empty, false) { Modulate = free ? Colors.White : new Color(0.62f, 0.58f, 0.54f) };
        return Wire(key, slot, () => $"{weapon?.Name ?? id}\n{(free ? weapon?.Description : "Dans ta main.")}");
    }

    private ItemSlot Wire(string key, ItemSlot slot, Func<string> about)
    {
        void Point()
        {
            _pointed = key;
            if (_asking is null && IsInstanceValid(_detail))
            {
                _detail.Text = about();
            }
        }

        slot.MouseEntered += Point;
        slot.FocusEntered += Point;
        // Différé : la case va disparaître quand la fenêtre se reconstruit.
        slot.Pressed += () => Callable.From(() => Move(key)).CallDeferred();
        slot.GuiInput += input =>
        {
            if (input is InputEventMouseButton { ButtonIndex: MouseButton.Left, ShiftPressed: true } click)
            {
                slot.AcceptEvent();
                if (click.Pressed)
                {
                    Callable.From(() => Ask(key)).CallDeferred();
                }
            }
        };
        return slot;
    }
}
