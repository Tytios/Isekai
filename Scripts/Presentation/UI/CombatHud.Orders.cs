using System;
using System.Collections.Generic;
using Godot;
using Isekai.Simulation.Combat;

namespace Isekai.Presentation.UI;

/// <summary>Consignes aux alliés : trois boutons au-dessus de « Valider le tour », seulement quand on a des alliés.</summary>
public partial class CombatHud
{
    private readonly Dictionary<AllyOrderKind, Button> _orderButtons = new();
    private Control _orderBox = null!;
    private PanelContainer _captainBox = null!;
    private Label _captainName = null!;
    private Label _captainWord = null!;

    /// <summary>Le joueur donne une consigne (ou reprend celle qui est en cours).</summary>
    public event Action<AllyOrderKind>? OrderPressed;

    /// <summary>État des consignes : la consigne en cours reste enfoncée.</summary>
    /// <param name="shown">Le héros a des alliés, et la main.</param>
    /// <param name="current">Consigne en cours.</param>
    /// <param name="pointing">Le joueur est en train de désigner la cible.</param>
    /// <param name="target">Nom de la cible désignée.</param>
    public void SetOrders(bool shown, AllyOrderKind? current, bool pointing, string? target)
    {
        _orderBox.Visible = shown;
        foreach ((AllyOrderKind kind, Button button) in _orderButtons)
        {
            button.SetPressedNoSignal(kind == current || (pointing && kind == AllyOrderKind.Focus));
        }

        _orderButtons[AllyOrderKind.Focus].Text = pointing ? "F2 · SUR QUI ?" : current == AllyOrderKind.Focus && target is not null ? $"F2 · SUR {target.ToUpperInvariant()}" : "F2 · TOUS SUR LUI";
    }

    /// <summary>
    /// Un autre mène le groupe : ce qu'il demande se lit là où seraient les boutons. Ce n'est qu'un avis, on joue comme on veut.
    /// </summary>
    public void SetCaptain((string Name, string Order)? captain)
    {
        _captainBox.Visible = captain is not null;
        if (captain is { } words)
        {
            _captainName.Text = $"{words.Name.ToUpperInvariant()} MÈNE";
            _captainWord.Text = $"« {words.Order} »";
        }
    }

    private Control BuildCaptain()
    {
        _captainBox = new PanelContainer { Visible = false, TooltipText = "Tu n'es pas à leur tête : suis son idée, ou la tienne.", MouseFilter = Control.MouseFilterEnum.Pass };
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 2);
        _captainName = new Label { ThemeTypeVariation = "SectionLabel", HorizontalAlignment = HorizontalAlignment.Center };
        _captainWord = new Label { HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(220, 0) };
        _captainWord.AddThemeColorOverride("font_color", Inks.Gold);
        box.AddChild(_captainName);
        box.AddChild(_captainWord);
        _captainBox.AddChild(box);
        return _captainBox;
    }

    private Control BuildOrders()
    {
        var box = new VBoxContainer { Visible = false };
        box.AddThemeConstantOverride("separation", 5);
        box.AddChild(new Label { Text = "TES ALLIÉS", ThemeTypeVariation = "SectionLabel", HorizontalAlignment = HorizontalAlignment.Center });
        Add(AllyOrderKind.Protect, "F1 · PROTÉGEZ-MOI", "Ils te collent. Une fois par tour, ton voisin prend le coup à ta place.");
        Add(AllyOrderKind.Focus, "F2 · TOUS SUR LUI", "Désigne un ennemi : ils s'acharnent sur lui jusqu'à ce qu'il tombe.");
        Add(AllyOrderKind.FallBack, "F3 · RECULEZ", "Ils s'écartent des ennemis, sans quitter le combat.");
        _orderBox = box;
        return box;

        void Add(AllyOrderKind kind, string text, string tooltip)
        {
            var button = new Button { Text = text, ToggleMode = true, FocusMode = Control.FocusModeEnum.None, TooltipText = tooltip + "\nAppuie de nouveau pour les laisser faire.", ClipText = true, CustomMinimumSize = new Vector2(220, 34) }.WithGlyph();
            button.AddThemeFontSizeOverride("font_size", 15);
            button.Pressed += () => OrderPressed?.Invoke(kind);
            _orderButtons[kind] = button;
            box.AddChild(button);
        }
    }
}
