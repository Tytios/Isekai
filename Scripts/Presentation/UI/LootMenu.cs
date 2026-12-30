using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Simulation.Town;

namespace Isekai.Presentation.UI;

/// <summary>Ce dont la fenêtre de butin a besoin (fourni par le contrôleur du monde).</summary>
public interface ILootHost
{
    string LootSummary { get; }

    /// <summary>Ce qui presse, ou rien : « à toi seul encore 4 min ».</summary>
    string HurryText(LootHeap heap);

    (Texture2D? Icon, string Name, string About) Describe(string key);

    /// <summary>Prend une case du tas (« i:objet », « w:arme », « copper ») ; renvoie ce qu'il y a à en dire.</summary>
    string TakeLoot(LootHeap heap, string key);
}

/// <summary>Le butin : un clic prend la case, un bouton prend tout, et ce qu'on laisse reste par terre.</summary>
public partial class LootMenu : MenuWindow
{
    private const int Columns = 7;

    private ILootHost _host = null!;
    private LootHeap? _heap;
    private VBoxContainer _content = null!;
    private Label _summary = null!;
    private Label _hurry = null!;
    private Label _detail = null!;
    private Button _all = null!;
    private double _sinceTick;

    public override void _Ready()
    {
        SetUp("banner_bag", "BUTIN", string.Empty, new Vector2(760, 520));
        _hurry = Line(string.Empty, align: HorizontalAlignment.Center);
        Box.AddChild(_hurry);
        _content = new VBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        Box.AddChild(_content);
        _detail = Line(string.Empty, "NoticeLabel", HorizontalAlignment.Center);
        _detail.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        Box.AddChild(_detail);
        KeepLines(_detail, 3);
        _summary = Line(string.Empty, align: HorizontalAlignment.Center);
        Box.AddChild(_summary);
        _all = ItemText.Action(string.Empty, TakeAll, true);
        _all.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        _all.CustomMinimumSize = new Vector2(280f, 0f);
        Box.AddChild(_all);
        CloseButton.Text = "LAISSER LE RESTE";
    }

    public void Open(ILootHost host, LootHeap heap)
    {
        _host = host;
        _heap = heap;
        Refresh(string.Empty);
        Show(Sfx.Stow);
        _all.GrabFocus();
    }

    public override void _Process(double delta)
    {
        if (!Visible || _heap is null || (_sinceTick += delta) < 0.5)
        {
            return;
        }

        _sinceTick = 0;
        _hurry.Text = _host.HurryText(_heap);
    }

    public override void _UnhandledInput(InputEvent inputEvent)
    {
        if (Visible && inputEvent.IsActionPressed(InputActions.Interact) && !inputEvent.IsEcho())
        {
            TakeAll();
            GetViewport().SetInputAsHandled();
            return;
        }

        base._UnhandledInput(inputEvent);
    }

    /// <summary>Vide le tas, et referme.</summary>
    public void TakeAll()
    {
        if (_heap is not { } heap)
        {
            return;
        }

        foreach (string key in Keys(heap).ToList())
        {
            _host.TakeLoot(heap, key);
        }

        Game.Instance.Audio.Play(Sfx.Stow);
        Close();
    }

    public void Take(string key)
    {
        if (_heap is not { } heap)
        {
            return;
        }

        string said = _host.TakeLoot(heap, key);
        Game.Instance.Audio.Play(key == "copper" ? Sfx.Coins : Sfx.Stow);
        if (heap.IsEmpty())
        {
            Close();
            return;
        }

        Refresh(said);
    }

    /// <summary>Contrôle : la fenêtre a la même hauteur pour un mot et pour une longue description.</summary>
    internal bool HoldsStill()
    {
        string text = _detail.Text;
        _detail.Text = "x";
        float before = _detail.GetCombinedMinimumSize().Y;
        _detail.Text = "x\n" + string.Join(" ", Enumerable.Repeat("xxxxxx", 60));
        float after = _detail.GetCombinedMinimumSize().Y;
        _detail.Text = text;
        return Mathf.IsEqualApprox(before, after);
    }

    protected override void Close()
    {
        _heap = null;
        base.Close();
    }

    private static IEnumerable<string> Keys(LootHeap heap)
        => heap.Weapons.Distinct().Select(w => "w:" + w).Concat(heap.Items.Keys.Select(i => "i:" + i)).Concat(heap.Copper > 0 ? new[] { "copper" } : Array.Empty<string>());

    private void Refresh(string message)
    {
        LootHeap heap = _heap!;
        ItemText.Clear(_content);
        _content.AddChild(ItemSlot.Grid(Keys(heap).Select(k => Slot(heap, k)), Columns, minimum: Columns * 2));
        _hurry.Text = _host.HurryText(heap);
        _summary.Text = _host.LootSummary;
        _detail.Text = message.Length > 0 ? message : "Prends ce qui te sert. Le reste ne t'en voudra pas.";
        _all.Text = $"TOUT PRENDRE  ({InputActions.KeyOf(InputActions.Interact)})";
    }

    private ItemSlot Slot(LootHeap heap, string key)
    {
        (Texture2D? icon, string name, string about) = _host.Describe(key);
        int count = key == "copper" ? 0 : key[0] == 'w' ? heap.Weapons.Count(w => w == key[2..]) : heap.Items[key[2..]];
        var slot = new ItemSlot(icon, string.Empty, key == "copper" ? Coins.Text(heap.Copper) : count > 1 ? $"×{count}" : string.Empty, false);
        void Point() => _detail.Text = $"{name}\n{about}";
        slot.MouseEntered += Point;
        slot.FocusEntered += Point;
        // Différé : la case va disparaître quand la fenêtre se reconstruit.
        slot.Pressed += () => Callable.From(() => Take(key)).CallDeferred();
        return slot;
    }
}
