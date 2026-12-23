using System.Linq;
using Godot;

namespace Isekai.Presentation.UI;

/// <summary>Petits avis sur le côté de l'écran : l'icône de ce qu'on ramasse, qui glisse, grossit un instant et s'efface.</summary>
public partial class PickupToasts : CanvasLayer
{
    private const int MaxShown = 5;
    private VBoxContainer _list = null!;

    public override void _Ready()
    {
        Layer = 4;
        _list = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.End, MouseFilter = Control.MouseFilterEnum.Ignore };
        _list.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.RightWide);
        _list.OffsetLeft = -330f;
        _list.OffsetRight = -24f;
        _list.OffsetTop = 260f;
        _list.OffsetBottom = -240f;
        _list.AddThemeConstantOverride("separation", 8);
        AddChild(_list);
    }

    public void Show(Texture2D? icon, string text, Color? color = null)
    {
        foreach (Node old in _list.GetChildren().SkipLast(MaxShown - 1))
        {
            old.QueueFree();
        }

        var panel = new PanelContainer { ThemeTypeVariation = "Row", MouseFilter = Control.MouseFilterEnum.Ignore, Modulate = Colors.White with { A = 0f } };
        var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 12);
        panel.AddChild(row);
        TextureRect? art = null;
        if (icon is not null)
        {
            art = new TextureRect { Texture = icon, Material = WarmArt.Icon, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, CustomMinimumSize = new Vector2(48, 48), PivotOffset = new Vector2(24, 24), MouseFilter = Control.MouseFilterEnum.Ignore };
            row.AddChild(art);
        }

        row.AddChild(new Label { Text = text, ThemeTypeVariation = "NoticeLabel", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, AutowrapMode = TextServer.AutowrapMode.WordSmart, VerticalAlignment = VerticalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore }.Tint(color ?? Inks.Cream));
        _list.AddChild(panel);

        Tween tween = panel.CreateTween();
        tween.TweenProperty(panel, "modulate:a", 1f, 0.15);
        if (art is not null)
        {
            art.Scale = Vector2.One * 0.4f;
            tween.Parallel().TweenProperty(art, "scale", Vector2.One, 0.45).SetTrans(Tween.TransitionType.Elastic).SetEase(Tween.EaseType.Out);
        }

        tween.TweenInterval(2.2);
        tween.TweenProperty(panel, "modulate:a", 0f, 0.5);
        tween.TweenCallback(Callable.From(panel.QueueFree));
    }
}
