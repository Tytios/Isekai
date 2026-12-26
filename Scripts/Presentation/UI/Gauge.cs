using System.Linq;
using Godot;

namespace Isekai.Presentation.UI;

/// <summary>Une jauge graduée : sa couleur dit ce que c'est, ses traits combien il en reste. Les chiffres viennent au survol.</summary>
public partial class Gauge : Control
{
    private const int MostParts = 12;
    private static readonly int[] Steps = { 1, 5, 10, 25, 50, 100, 250, 500 };

    private readonly string _name;
    private readonly Color _color;
    private int _value;
    private int _max;

    public Gauge(string name, Color color, float height)
    {
        (_name, _color) = (name, color);
        CustomMinimumSize = new Vector2(0f, height);
        MouseFilter = MouseFilterEnum.Pass;
    }

    /// <summary>Valeur d'un trait : la plus petite qui ne serre pas trop la jauge.</summary>
    public static int StepFor(int max) => Steps.FirstOrDefault(s => max <= s * MostParts, Steps[^1]);

    public void Set(int value, int max)
    {
        if (value == _value && max == _max)
        {
            return;
        }

        (_value, _max) = (value, max);
        TooltipText = $"{_name} : {value} / {max}";
        QueueRedraw();
    }

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), Inks.Hollow);
        if (_max <= 0)
        {
            return;
        }

        float full = Size.X * Mathf.Clamp(_value / (float)_max, 0f, 1f);
        DrawRect(new Rect2(0f, 0f, full, Size.Y), _color);
        int step = StepFor(_max);
        for (int at = step; at < _max; at += step)
        {
            // Sombre sur le plein, claire sur le creux : la graduation se lit des deux côtés.
            float x = Mathf.Round(Size.X * at / _max);
            DrawRect(new Rect2(x - 1f, 0f, 2f, Size.Y), x <= full ? Inks.Hollow with { A = 0.75f } : _color with { A = 0.35f });
        }
    }
}
