using System.Linq;
using Godot;

namespace Isekai.Presentation.UI;

/// <summary>
/// Blason d'une compagnie, dessiné à la plume d'après son nom : le même nom donne toujours le même blason. Un champ
/// en deux tons et un seul emblème, pris dans la vie d'un aventurier (jamais un signe religieux).
/// </summary>
public partial class CompanyCrest : Control
{
    private static readonly (Color Field, Color Second)[] Tones =
    {
        (new(0.12f, 0.20f, 0.38f), new(0.20f, 0.34f, 0.56f)),
        (new(0.34f, 0.12f, 0.14f), new(0.50f, 0.20f, 0.20f)),
        (new(0.11f, 0.27f, 0.22f), new(0.18f, 0.40f, 0.32f)),
        (new(0.27f, 0.17f, 0.36f), new(0.39f, 0.26f, 0.50f)),
        (new(0.33f, 0.23f, 0.12f), new(0.48f, 0.35f, 0.18f)),
        (new(0.18f, 0.21f, 0.26f), new(0.30f, 0.35f, 0.42f)),
    };

    private static readonly Color Charge = new(0.92f, 0.88f, 0.76f);

    private readonly int _seed;
    private readonly Color _rim;
    private readonly bool _fallen;

    /// <param name="name">Nom de la compagnie.</param>
    /// <param name="rim">Couleur du lien avec le héros.</param>
    /// <param name="fallen">Compagnie disparue : blason terni et fêlé.</param>
    /// <param name="size">Hauteur, en pixels.</param>
    public CompanyCrest(string name, Color rim, bool fallen, float size)
    {
        (_seed, _rim, _fallen) = (name.Aggregate(23, (h, c) => ((h * 31) + c) % 99991), rim, fallen);
        CustomMinimumSize = new Vector2(size * 0.84f, size);
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
        SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public CompanyCrest()
    {
    }

    public override void _Draw()
    {
        float unit = Mathf.Min(Size.X / 0.84f, Size.Y) * 0.5f;
        Vector2 middle = Size * 0.5f;
        (Color field, Color second) = Tones[_seed % Tones.Length];
        Color charge = Charge;
        if (_fallen)
        {
            (field, second, charge) = (Dull(field), Dull(second), Dull(charge));
        }

        Vector2[] shield = Points(-0.76f, -0.86f, 0.76f, -0.86f, 0.76f, 0.02f, 0.56f, 0.46f, 0f, 0.92f, -0.56f, 0.46f, -0.76f, 0.02f);
        DrawColoredPolygon(shield, field);
        Vector2[] part = (_seed / 7 % 4) switch
        {
            0 => Points(0f, -0.86f, 0.76f, -0.86f, 0.76f, 0.02f, 0.56f, 0.46f, 0f, 0.92f),
            1 => Points(-0.76f, -0.86f, 0.76f, -0.86f, 0.76f, -0.46f, -0.76f, -0.46f),
            2 => Points(0.76f, -0.86f, 0.76f, 0.02f, 0.56f, 0.46f, 0f, 0.92f, -0.56f, 0.46f),
            _ => Points(-0.76f, 0.02f, 0f, -0.42f, 0.76f, 0.02f, 0.56f, 0.46f, 0f, 0.92f, -0.56f, 0.46f),
        };
        DrawColoredPolygon(part, second);
        Emblem(_seed / 31 % 7, charge);
        DrawPolyline(shield.Append(shield[0]).ToArray(), _rim, unit * 0.09f, true);
        if (_fallen)
        {
            DrawPolyline(Points(0.30f, -0.86f, 0.08f, -0.40f, 0.26f, -0.08f, -0.06f, 0.30f, 0.06f, 0.88f), Inks.Outline, unit * 0.07f, true);
        }

        Vector2[] Points(params float[] flat)
        {
            var points = new Vector2[flat.Length / 2];
            for (int i = 0; i < points.Length; i++)
            {
                points[i] = middle + (new Vector2(flat[i * 2], flat[(i * 2) + 1]) * unit);
            }

            return points;
        }

        void Fill(Color color, params float[] flat) => DrawColoredPolygon(Points(flat), color);

        void Emblem(int kind, Color ink)
        {
            switch (kind)
            {
                case 0:
                    // Deux sommets.
                    Fill(ink, -0.52f, 0.30f, -0.18f, -0.30f, 0.04f, 0.06f, 0.20f, -0.14f, 0.52f, 0.30f);
                    break;
                case 1:
                    // Une tour.
                    Fill(ink, -0.26f, 0.38f, -0.26f, -0.12f, -0.36f, -0.12f, -0.36f, -0.42f, -0.18f, -0.42f, -0.18f, -0.28f, -0.09f, -0.28f, -0.09f, -0.42f, 0.09f, -0.42f, 0.09f, -0.28f, 0.18f, -0.28f, 0.18f, -0.42f, 0.36f, -0.42f, 0.36f, -0.12f, 0.26f, -0.12f, 0.26f, 0.38f);
                    Fill(field, -0.09f, 0.38f, -0.09f, 0.12f, 0f, 0.02f, 0.09f, 0.12f, 0.09f, 0.38f);
                    break;
                case 2:
                    // Un sapin.
                    Fill(ink, 0f, -0.52f, 0.24f, -0.16f, 0.12f, -0.16f, 0.36f, 0.24f, 0.07f, 0.24f, 0.07f, 0.42f, -0.07f, 0.42f, -0.07f, 0.24f, -0.36f, 0.24f, -0.12f, -0.16f, -0.24f, -0.16f);
                    break;
                case 3:
                    // Une rivière.
                    for (int i = -1; i <= 1; i++)
                    {
                        float y = i * 0.24f;
                        DrawPolyline(Points(-0.50f, y, -0.26f, y - 0.10f, 0f, y, 0.26f, y + 0.10f, 0.50f, y), ink, unit * 0.10f, true);
                    }

                    break;
                case 4:
                    // Une patte de loup.
                    Fill(ink, -0.24f, 0.30f, -0.18f, 0.04f, 0f, -0.06f, 0.18f, 0.04f, 0.24f, 0.30f, 0f, 0.38f);
                    foreach ((float x, float y) in new[] { (-0.36f, -0.10f), (-0.14f, -0.32f), (0.14f, -0.32f), (0.36f, -0.10f) })
                    {
                        DrawCircle(middle + (new Vector2(x, y) * unit), unit * 0.10f, ink);
                    }

                    break;
                case 5:
                    // Une flamme.
                    Fill(ink, 0.02f, -0.54f, 0.16f, -0.20f, 0.30f, -0.26f, 0.34f, 0.12f, 0.18f, 0.40f, -0.18f, 0.40f, -0.34f, 0.12f, -0.24f, -0.12f, -0.12f, -0.02f);
                    Fill(second, 0.02f, 0.02f, 0.14f, 0.22f, 0.06f, 0.38f, -0.08f, 0.38f, -0.12f, 0.20f);
                    break;
                default:
                    // Un marteau.
                    Fill(ink, -0.36f, -0.42f, 0.28f, -0.42f, 0.40f, -0.28f, 0.28f, -0.14f, -0.36f, -0.14f);
                    Fill(ink, -0.10f, -0.14f, 0.06f, -0.14f, 0.06f, 0.44f, -0.10f, 0.44f);
                    break;
            }
        }
    }

    private static Color Dull(Color color)
    {
        float grey = (color.R + color.G + color.B) / 3f;
        return new Color(grey, grey, grey).Lerp(color, 0.25f).Darkened(0.25f);
    }
}
