using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;

namespace Isekai.Presentation.UI;

/// <summary>
/// Les deux barres du tour (notes de conception §7.10) : la <b>file d'actions</b> au-dessus de la
/// main (ce que le héros va faire quand il validera) et la <b>barre d'initiative</b> en haut
/// (qui joue après qui). Ce sont deux barres distinctes : l'une se compose, l'autre se lit.
/// </summary>
public partial class CombatHud
{
    private static readonly Color HaloColor = Inks.Halo;
    private static readonly Color EmberColor = Inks.Ember;
    private static readonly Color PanelBack = new(0.035f, 0.05f, 0.085f, 0.88f);

    private HBoxContainer _planBar = null!;
    private HBoxContainer _initiativeBar = null!;

    /// <summary>Anneau de la parade en temps réel (§7.11), placé par le contrôleur de combat.</summary>
    public ReactionRing Reaction { get; private set; } = null!;

    /// <summary>Une action de la file : titre court, vignette, coût et PD restants après elle.</summary>
    public sealed record PlanSlot(string Title, Texture2D? Art, int Cost, int PointsAfter, bool IsMove, string? Combo = null);

    /// <summary>Un combattant dans la barre d'initiative.</summary>
    public sealed record InitiativeEntry(Texture2D? Portrait, string Name, bool PlayerSide, bool IsCurrent, int Hp, int MaxHp);

    /// <summary>Clic sur une action de la file : le joueur veut la retirer.</summary>
    public event Action<int>? PlanSlotPressed;

    /// <summary>Une action glissée à une autre place de la file : ancien rang, nouveau rang.</summary>
    public event Action<int, int>? PlanSlotMoved;

    private readonly List<Button> _planTiles = new();
    private ColorRect _planMark = null!;
    private int _draggedSlot = -1;

    /// <summary>Tuiles de la file, dans l'ordre (sondes).</summary>
    public IReadOnlyList<Control> PlanTiles => _planTiles;

    public override void _Notification(int what)
    {
        // Lâché, où que ce soit : la file redevient transparente aux clics vers le terrain.
        if (what == Node.NotificationDragEnd && _draggedSlot >= 0)
        {
            _draggedSlot = -1;
            _planMark.Visible = false;
            _planBar.MouseFilter = Control.MouseFilterEnum.Ignore;
        }
    }

    /// <summary>On saisit une tuile : elle suit la souris, et toute la file peut la recevoir.</summary>
    private Variant GrabSlot(Button tile, PlanSlot slot, int index)
    {
        if (_planTiles.Count < 2)
        {
            return default;
        }

        _draggedSlot = index;
        _planBar.MouseFilter = Control.MouseFilterEnum.Stop;
        var preview = new Label { Text = slot.Title, ThemeTypeVariation = "NoticeLabel" };
        AddOutline(preview, 6);
        tile.SetDragPreview(preview);
        tile.Modulate = new Color(1f, 1f, 1f, 0.35f);
        PlaySound(UiSound.Hover);
        return index;
    }

    /// <summary>Le rang qu'aurait l'action si on la lâchait ici, avec un trait doré à cet endroit.</summary>
    private bool ShowDropSpot(Control under, Vector2 at)
    {
        if (_draggedSlot < 0 || _draggedSlot >= _planTiles.Count)
        {
            return false;
        }

        int spot = DropRank(under, at);
        List<Button> others = _planTiles.Where((_, i) => i != _draggedSlot).ToList();
        float x = spot < others.Count ? others[spot].GlobalPosition.X - 9f : others[^1].GetGlobalRect().End.X + 5f;
        _planMark.Visible = true;
        _planMark.GlobalPosition = new Vector2(x, others[0].GlobalPosition.Y - 4f);
        _planMark.Size = new Vector2(4f, others[0].Size.Y + 8f);
        return true;
    }

    private int DropRank(Control under, Vector2 at)
    {
        float x = (under.GetGlobalTransform() * at).X;
        return _planTiles.Where((tile, i) => i != _draggedSlot && tile.GetGlobalRect().GetCenter().X < x).Count();
    }

    private void DropSlot(int from, Control under, Vector2 at)
    {
        int to = DropRank(under, at);
        if (from != to)
        {
            PlanSlotMoved?.Invoke(from, to);
        }
    }

    /// <summary>Affiche la file d'actions (vide : la barre affiche juste l'invitation à composer).</summary>
    public void SetPlan(IReadOnlyList<PlanSlot> slots, int pointsLeft, bool visible)
    {
        _planBar.Visible = visible;
        _planTiles.Clear();
        _planMark.Visible = false;
        foreach (Node child in _planBar.GetChildren())
        {
            _planBar.RemoveChild(child);
            child.QueueFree();
        }

        if (!visible)
        {
            return;
        }

        var head = new Label { Text = slots.Count == 0 ? "FILE VIDE · COMPOSE TON TOUR" : "TON TOUR :", ThemeTypeVariation = "MutedLabel", SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        AddOutline(head, 4);
        _planBar.AddChild(head);

        for (int i = 0; i < slots.Count; i++)
        {
            if (i > 0)
            {
                var arrow = new Label { Text = "›", ThemeTypeVariation = "MutedLabel", SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
                _planBar.AddChild(arrow);
            }

            Button tile = MakePlanSlot(slots[i], i);
            _planTiles.Add(tile);
            _planBar.AddChild(tile);
        }

        var points = new Label { Text = $"   {pointsLeft} PD RESTANTS", SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        points.AddThemeColorOverride("font_color", DpColor);
        AddOutline(points, 4);
        _planBar.AddChild(points);
    }

    /// <summary>Affiche l'ordre de jeu, en commençant par le combattant dont c'est le tour.</summary>
    public void SetInitiative(IReadOnlyList<InitiativeEntry> entries)
    {
        foreach (Node child in _initiativeBar.GetChildren())
        {
            _initiativeBar.RemoveChild(child);
            child.QueueFree();
        }

        _initiativeBar.Visible = entries.Count > 0;
        foreach (InitiativeEntry entry in entries)
        {
            _initiativeBar.AddChild(MakeInitiativeTile(entry));
        }
    }

    private Button MakePlanSlot(PlanSlot slot, int index)
    {
        Color accent = slot.IsMove ? HaloColor : GoldFlash;
        var button = new Button
        {
            FocusMode = Control.FocusModeEnum.None,
            CustomMinimumSize = new Vector2(112, 54),
            TooltipText = $"Clic : retirer cette action (et celles qui en dépendent).\nGlisser, ou Maj + {index + 1} : changer l'ordre.",
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
        };
        // Carte qui termine un enchaînement (§7.11) : cadre doré épais et nom du coup offert.
        StyleBoxFlat normal = Framed(PanelBack, slot.Combo is null ? accent : GoldFlash, slot.Combo is null ? 1 : 3);
        StyleBoxFlat hover = Framed(new Color(0.12f, 0.06f, 0.08f, 0.92f), EmberColor, 2);
        button.AddThemeStyleboxOverride("normal", normal);
        button.AddThemeStyleboxOverride("hover", hover);
        button.AddThemeStyleboxOverride("pressed", hover);

        var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        row.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        row.OffsetLeft = 5;
        row.OffsetRight = -6;
        row.AddThemeConstantOverride("separation", 6);
        if (slot.Art is not null)
        {
            row.AddChild(Thumbnail(slot.Art, new Vector2(40, 40)));
        }

        var text = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.Center, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        text.AddThemeConstantOverride("separation", -2);
        var title = new Label { Text = slot.Title, ThemeTypeVariation = "NoticeLabel", MouseFilter = Control.MouseFilterEnum.Ignore };
        title.AddThemeFontSizeOverride("font_size", 17);
        title.AddThemeColorOverride("font_color", accent);
        var cost = new Label { Text = slot.Cost > 0 ? $"{slot.Cost} PD" : "GRATUIT", ThemeTypeVariation = "MutedLabel", MouseFilter = Control.MouseFilterEnum.Ignore };
        cost.AddThemeFontSizeOverride("font_size", 15);
        text.AddChild(title);
        text.AddChild(cost);
        if (slot.Combo is { } combo)
        {
            var comboLabel = new Label { Text = "+ " + combo, ThemeTypeVariation = "NoticeLabel", MouseFilter = Control.MouseFilterEnum.Ignore };
            comboLabel.AddThemeFontSizeOverride("font_size", 15);
            comboLabel.AddThemeColorOverride("font_color", GoldFlash);
            text.AddChild(comboLabel);
            button.TooltipText = $"Enchaînement : {combo}. Un QTE suivra cette carte pour un coup gratuit.\n" + button.TooltipText;
        }

        row.AddChild(text);
        button.AddChild(row);

        // La largeur suit le titre : la tuile grandit au lieu de couper le texte.
        button.CustomMinimumSize = new Vector2(Mathf.Max(112, 58 + Mathf.Max(slot.Title.Length, (slot.Combo?.Length ?? 0) + 2) * 8), slot.Combo is null ? 54 : 66);
        button.Pressed += () =>
        {
            PlaySound(UiSound.Cancel);
            PlanSlotPressed?.Invoke(index);
        };

        button.SetDragForwarding(
            Callable.From((Vector2 _) => GrabSlot(button, slot, index)),
            Callable.From((Vector2 at, Variant _) => ShowDropSpot(button, at)),
            Callable.From((Vector2 at, Variant from) => DropSlot(from.AsInt32(), button, at)));

        // Apparition : la tuile arrive par le haut, comme posée dans la file.
        button.Modulate = new Color(1, 1, 1, 0);
        Tween tween = button.CreateTween();
        tween.TweenProperty(button, "modulate:a", 1f, 0.15);
        return button;
    }

    private static Control MakeInitiativeTile(InitiativeEntry entry)
    {
        Color accent = entry.PlayerSide ? HaloColor : EmberColor;
        float size = entry.IsCurrent ? 58 : 44;
        var tile = new PanelContainer
        {
            CustomMinimumSize = new Vector2(size, size),
            SizeFlagsVertical = Control.SizeFlags.ShrinkBegin,
            TooltipText = $"{entry.Name}   PV {entry.Hp}/{entry.MaxHp}",
            MouseFilter = Control.MouseFilterEnum.Pass,
        };
        tile.AddThemeStyleboxOverride("panel", Framed(PanelBack, accent, entry.IsCurrent ? 3 : 1));

        var stack = new Control { MouseFilter = Control.MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(size, size) };
        if (entry.Portrait is not null)
        {
            TextureRect portrait = Thumbnail(entry.Portrait, new Vector2(size, size));
            portrait.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            stack.AddChild(portrait);
        }
        else
        {
            // Pas de portrait (allié, héros sans image) : l'initiale suffit à le repérer.
            var initial = new Label
            {
                Text = entry.Name.Length > 0 ? entry.Name[..1].ToUpperInvariant() : "?",
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            initial.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            initial.AddThemeFontSizeOverride("font_size", entry.IsCurrent ? 26 : 20);
            initial.AddThemeColorOverride("font_color", accent);
            stack.AddChild(initial);
        }

        // Petite jauge de PV sous la vignette.
        var hpBack = new ColorRect { Color = new Color(0, 0, 0, 0.7f), MouseFilter = Control.MouseFilterEnum.Ignore };
        hpBack.SetAnchorsPreset(Control.LayoutPreset.BottomWide);
        hpBack.OffsetTop = -5;
        var hpFill = new ColorRect { Color = entry.PlayerSide ? StaminaColor : HpColor, MouseFilter = Control.MouseFilterEnum.Ignore };
        hpFill.AnchorBottom = 1f;
        hpFill.AnchorRight = entry.MaxHp > 0 ? Mathf.Clamp((float)entry.Hp / entry.MaxHp, 0f, 1f) : 0f;
        hpBack.AddChild(hpFill);
        stack.AddChild(hpBack);
        tile.AddChild(stack);
        return tile;
    }

    private Tween? _handTween;
    private bool _handLowered;

    /// <summary>
    /// Abaisse la main (et la file) pendant le tour des autres : le terrain reste dégagé pour
    /// lire les attaques ennemies et parer (§7.11). Elle remonte quand le joueur a la main.
    /// </summary>
    public void LowerHand(bool lowered)
    {
        if (lowered == _handLowered)
        {
            return;
        }

        _handLowered = lowered;
        var area = _hand.GetParent<Control>();
        // Cibles absolues (et non un décalage) : un aller-retour interrompu ne dérive pas.
        float shift = lowered ? HandLowerOffset : 0f;
        _handTween?.Kill();
        _handTween = area.CreateTween().SetParallel();
        _handTween.TweenProperty(area, "offset_top", HandAreaTop + shift, 0.25).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
        _handTween.TweenProperty(area, "offset_bottom", HandAreaBottom + shift, 0.25).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
    }

    private const float HandLowerOffset = 190f;
    private const float HandAreaTop = -CardHeight - 168;
    private const float HandAreaBottom = -58;

    private Control BuildInitiativeBar()
    {
        _initiativeBar = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false, Alignment = BoxContainer.AlignmentMode.Center };
        _initiativeBar.AddThemeConstantOverride("separation", 6);
        _initiativeBar.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
        _initiativeBar.OffsetTop = 100;
        _initiativeBar.GrowHorizontal = Control.GrowDirection.Both;
        return _initiativeBar;
    }

    private HBoxContainer BuildPlanBar()
    {
        _planBar = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false, Alignment = BoxContainer.AlignmentMode.Center, CustomMinimumSize = new Vector2(0, 54) };
        _planBar.AddThemeConstantOverride("separation", 6);
        _planBar.SetDragForwarding(
            Callable.From((Vector2 _) => default(Variant)),
            Callable.From((Vector2 at, Variant _) => ShowDropSpot(_planBar, at)),
            Callable.From((Vector2 at, Variant from) => DropSlot(from.AsInt32(), _planBar, at)));
        _planMark = new ColorRect { Color = GoldFlash, Visible = false, TopLevel = true, ZIndex = 5, MouseFilter = Control.MouseFilterEnum.Ignore };
        AddChild(_planMark);
        return _planBar;
    }

    private static StyleBoxFlat Framed(Color back, Color border, int width)
    {
        StyleBoxFlat box = Flat(back);
        box.BorderColor = border;
        box.SetBorderWidthAll(width);
        return box;
    }
}
