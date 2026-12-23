using System.Collections.Generic;
using Godot;
using Isekai.Simulation.Town;

namespace Isekai.Presentation.UI;

/// <summary>Une somme en vraies pièces : un disque frappé par métal, et son nombre.</summary>
public partial class PurseView : Control
{
    private readonly float _coin;
    private readonly int _fontSize;
    private int _copper;

    public PurseView(int copper = 0, float height = 30f)
    {
        _coin = height * 0.42f;
        _fontSize = (int)(height * 0.72f);
        MouseFilter = MouseFilterEnum.Ignore;
        SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
        Copper = copper;
    }

    public PurseView()
        : this(0)
    {
    }

    /// <summary>La somme affichée, en cuivre.</summary>
    public int Copper
    {
        get => _copper;
        set
        {
            _copper = value;
            float width = 0f;
            foreach ((_, int count) in Coins.Change(value))
            {
                width += Step(count);
            }

            CustomMinimumSize = new Vector2(width, (_coin * 2f) + 6f);
            TooltipText = Coins.Text(value);
            QueueRedraw();
        }
    }

    /// <summary>Teinte d'un métal.</summary>
    public static Color MetalColor(CoinMetal metal) => metal switch
    {
        CoinMetal.Platinum => new Color(0.72f, 0.93f, 1f),
        CoinMetal.Gold => Inks.Gold,
        CoinMetal.Silver => new Color(0.80f, 0.84f, 0.90f),
        _ => new Color(0.86f, 0.50f, 0.30f),
    };

    private float Step(int count) => (_coin * 2f) + 7f + GetThemeDefaultFont().GetStringSize(count.ToString(), fontSize: _fontSize).X + 16f;

    public override void _Draw()
    {
        Font font = GetThemeDefaultFont();
        float x = 0f;
        float middle = Size.Y * 0.5f;
        foreach ((CoinMetal metal, int count) in Coins.Change(_copper))
        {
            Color color = MetalColor(metal);
            var at = new Vector2(x + _coin, middle);
            DrawCircle(at + new Vector2(0f, 1.5f), _coin, color.Darkened(0.6f));
            DrawCircle(at, _coin, color.Darkened(0.25f));
            DrawCircle(at, _coin * 0.78f, color);
            // Un hexagone frappé au centre : la monnaie de ce monde.
            var hex = new List<Vector2>();
            for (int i = 0; i < 6; i++)
            {
                hex.Add(at + (Vector2.Up.Rotated(Mathf.Tau * i / 6f) * _coin * 0.46f));
            }

            DrawColoredPolygon(hex.ToArray(), color.Darkened(0.35f));
            DrawArc(at, _coin * 0.6f, Mathf.Pi * 1.05f, Mathf.Pi * 1.6f, 8, color.Lightened(0.55f), 1.6f, true);
            DrawString(font, new Vector2(x + (_coin * 2f) + 7f, middle + (_fontSize * 0.36f)), count.ToString(), fontSize: _fontSize, modulate: Inks.Text);
            x += Step(count);
        }
    }
}
