using System;
using Godot;
using Isekai.Core;
using Isekai.Simulation.Town;

namespace Isekai.Presentation.UI;

/// <summary>
/// « Combien ? » : une glissière, moins et plus, tout ou la moitié, et un bouton qui confirme avec le prix du
/// nombre choisi. Sert à vendre, acheter, jeter et couper une pile.
/// </summary>
public partial class AmountPicker : VBoxContainer
{
    private readonly Label _count = new() { ThemeTypeVariation = "NoticeLabel", CustomMinimumSize = new Vector2(96, 0), HorizontalAlignment = HorizontalAlignment.Center };
    private readonly HSlider _slider;
    private readonly Button _confirm;
    private readonly string _verb;
    private readonly int _most;
    private readonly Func<int, int>? _price;
    private readonly Action<int> _done;

    /// <param name="verb">Ce qu'on va faire (« VENDRE »).</param>
    /// <param name="what">De quoi il s'agit.</param>
    /// <param name="most">Le plus possible.</param>
    /// <param name="start">Nombre proposé.</param>
    /// <param name="price">Prix de ce nombre, en cuivre (<c>null</c> : rien à payer).</param>
    /// <param name="done">Le joueur confirme.</param>
    /// <param name="cancel">Il change d'avis.</param>
    public AmountPicker(string verb, string what, int most, int start, Func<int, int>? price, Action<int> done, Action cancel)
    {
        (_verb, _most, _price, _done) = (verb, most, price, done);
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        AddThemeConstantOverride("separation", 10);
        AddChild(new Label { Text = what.ToUpperInvariant(), ThemeTypeVariation = "NoticeLabel" });

        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 10);
        AddChild(row);
        _slider = new HSlider { MinValue = 1, MaxValue = most, Step = 1, Value = start, CustomMinimumSize = new Vector2(120, 32), SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        _slider.ValueChanged += _ =>
        {
            Game.Instance.Audio.PlayUi(UiSound.Hover);
            ShowCount();
        };
        _slider.GuiInput += input =>
        {
            if (input.IsActionPressed("ui_accept"))
            {
                _slider.AcceptEvent();
                Confirm();
            }
        };
        row.AddChild(Small("−", () => _slider.Value--));
        row.AddChild(_slider);
        row.AddChild(Small("+", () => _slider.Value++));
        row.AddChild(_count);

        // Deux rangées courtes : sur une seule, la fin sortait du sac (retour de l'auteur, 31/12/2026).
        var bottom = new HBoxContainer();
        bottom.AddThemeConstantOverride("separation", 8);
        AddChild(bottom);
        bottom.AddChild(Small("1", () => _slider.Value = 1));
        bottom.AddChild(Small("½", () => _slider.Value = Math.Max(1, most / 2)));
        bottom.AddChild(Small("TOUT", () => _slider.Value = most));
        bottom.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        Button no = ItemText.Action(string.Empty, cancel).WithGlyph("close");
        no.TooltipText = "Annuler";
        no.CustomMinimumSize = new Vector2(48, 0);
        bottom.AddChild(no);
        _confirm = ItemText.Action(verb, Confirm);
        _confirm.CustomMinimumSize = new Vector2(190, 0);
        bottom.AddChild(_confirm);
        ShowCount();
    }

    /// <summary>Nombre choisi.</summary>
    public int Amount => (int)_slider.Value;

    // Différé : la fenêtre vient d'être reconstruite, et choisirait sinon une autre case.
    public override void _Ready() => Callable.From(() =>
    {
        if (IsInstanceValid(this) && IsInsideTree() && !IsQueuedForDeletion())
        {
            _slider.GrabFocus();
        }
    }).CallDeferred();

    /// <summary>Fixe le nombre et confirme (contrôles automatiques).</summary>
    public void Take(int count)
    {
        _slider.Value = count;
        Confirm();
    }

    private void Confirm() => _done(Amount);

    private void ShowCount()
    {
        _count.Text = $"{Amount} / {_most}";
        _confirm.Text = $"{_verb} {Amount}" + (_price is null ? string.Empty : $"  ·  {Coins.Text(_price(Amount))}");
    }

    private static Button Small(string text, Action pressed)
    {
        Button button = ItemText.Action(text, () =>
        {
            Game.Instance.Audio.PlayUi(UiSound.Click);
            pressed();
        });
        button.CustomMinimumSize = new Vector2(52, 0);
        return button;
    }
}
