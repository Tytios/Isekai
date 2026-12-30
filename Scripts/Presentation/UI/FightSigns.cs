using System.Collections.Generic;
using Godot;
using Isekai.Core;
using Isekai.Simulation.World;

namespace Isekai.Presentation.UI;

/// <summary>Un combat des autres, vu pendant l'exploration.</summary>
/// <param name="At">Où il se tient, à l'écran.</param>
/// <param name="Access">Ce que le héros peut y faire.</param>
/// <param name="Left">Part de l'attente qui reste, de 0 à 1.</param>
/// <param name="Seconds">Secondes avant l'assaut.</param>
/// <param name="Beasts">Une querelle entre monstres : il n'y a personne à rejoindre.</param>
public readonly record struct FightSign(Vector2 At, FightAccess Access, float Left, int Seconds, bool Beasts);

/// <summary>
/// Les icônes au-dessus des combats que le héros croise (demande de l'auteur du 25/12/2026) : deux épées, et un insigne
/// qui dit d'un coup d'œil si l'on peut entrer. La forme change avec la couleur, pour qui les distingue mal. Le cercle
/// se vide jusqu'à l'assaut. Tout est tracé ici, à taille fixe : lisible de loin, sans image.
/// </summary>
public partial class FightSigns : Control
{
    private const float Radius = 34f;

    private IReadOnlyList<FightSign> _signs = System.Array.Empty<FightSign>();

    public override void _Ready()
    {
        SetAnchorsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public void Show(IReadOnlyList<FightSign> signs)
    {
        if (signs.Count == 0 && _signs.Count == 0)
        {
            return;
        }

        _signs = signs;
        QueueRedraw();
    }

    public static Color ColorOf(FightAccess access) => access switch
    {
        FightAccess.Open => Inks.Good,
        FightAccess.TooFar => Inks.Gold,
        FightAccess.Exhausted => Inks.Amethyst,
        FightAccess.Refused => Inks.Ember,
        _ => Inks.Faded,
    };

    private static string Caption(FightSign sign) => sign.Access switch
    {
        FightAccess.Open when sign.Beasts => $"{InputActions.KeyOf(InputActions.Interact)} : S'EN MÊLER",
        FightAccess.TooFar when sign.Beasts => "APPROCHE-TOI",
        FightAccess.Open => $"{InputActions.KeyOf(InputActions.Interact)} : REJOINDRE  ·  {sign.Seconds} s",
        FightAccess.TooFar => $"APPROCHE-TOI  ·  {sign.Seconds} s",
        FightAccess.Exhausted => "TROP DE FATIGUE",
        FightAccess.Refused => "ILS NE VEULENT PAS DE TOI",
        _ => sign.Beasts ? "ENTRE MONSTRES" : "DÉJÀ ENGAGÉ",
    };

    public override void _Draw()
    {
        foreach (FightSign sign in _signs)
        {
            Color color = ColorOf(sign.Access);
            bool open = sign.Access == FightAccess.Open;
            float beat = open ? 1f + (0.05f * Mathf.Sin(Time.GetTicksMsec() / 160f)) : 1f;
            DrawSetTransform(sign.At, 0f, Vector2.One * beat);
            DrawCircle(Vector2.Zero, Radius + 6f, new Color(0.02f, 0.03f, 0.07f, 0.8f), antialiased: true);
            DrawArc(Vector2.Zero, Radius, 0f, Mathf.Tau, 64, new Color(color, 0.3f), 3f, true);
            if (sign.Left > 0f)
            {
                float from = -Mathf.Pi / 2f;
                DrawArc(Vector2.Zero, Radius, from, from + (Mathf.Tau * sign.Left), 64, color, open ? 6f : 4.5f, true);
            }

            Color steel = sign.Access is FightAccess.Open or FightAccess.TooFar ? Inks.Text : Inks.Faded;
            DrawSword(-1f, steel);
            DrawSword(1f, steel);
            DrawBadge(sign.Access, color);
            DrawCaption(Caption(sign), color);
        }

        DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
    }

    /// <summary>Une épée en diagonale, pointe en haut du côté demandé.</summary>
    private void DrawSword(float side, Color steel)
    {
        Vector2 P(float along, float across)
        {
            // « Along » suit la lame, de la garde vers la pointe ; « across » s'en écarte.
            var way = new Vector2(side * 0.7071f, -0.7071f);
            return (way * along) + (new Vector2(-way.Y, way.X) * across);
        }

        DrawColoredPolygon(new[] { P(-7f, -2.6f), P(17f, -2.6f), P(23f, 0f), P(17f, 2.6f), P(-7f, 2.6f) }, steel);
        DrawLine(P(-6f, 0f), P(18f, 0f), steel.Darkened(0.35f), 1.2f, true);
        DrawLine(P(-8.5f, -7f), P(-8.5f, 7f), Inks.Gold.Darkened(0.15f), 3.4f, true);
        DrawLine(P(-9f, 0f), P(-17f, 0f), Inks.Gold.Darkened(0.4f), 3.4f, true);
        DrawCircle(P(-18f, 0f), 2.6f, Inks.Gold.Darkened(0.15f), antialiased: true);
    }

    /// <summary>L'insigne, en bas à droite : plus, pas à faire, réserve vide, main levée ou cadenas.</summary>
    private void DrawBadge(FightAccess access, Color color)
    {
        var at = new Vector2(25f, 23f);
        Color ink = Inks.Outline with { A = 1f };
        DrawCircle(at, 15.5f, ink, antialiased: true);
        DrawCircle(at, 13f, color, antialiased: true);
        switch (access)
        {
            case FightAccess.Open:
                DrawLine(at - new Vector2(7f, 0f), at + new Vector2(7f, 0f), ink, 4f);
                DrawLine(at - new Vector2(0f, 7f), at + new Vector2(0f, 7f), ink, 4f);
                break;
            case FightAccess.TooFar:
                // Deux chevrons : avance.
                foreach (float x in new[] { -5f, 1.5f })
                {
                    DrawPolyline(new[] { at + new Vector2(x, -6f), at + new Vector2(x + 5f, 0f), at + new Vector2(x, 6f) }, ink, 3.2f, true);
                }

                break;
            case FightAccess.Exhausted:
                // Une réserve presque vide.
                DrawRect(new Rect2(at + new Vector2(-8f, -4.5f), new Vector2(14f, 9f)), ink, false, 2.4f);
                DrawRect(new Rect2(at + new Vector2(6.5f, -2f), new Vector2(2.5f, 4f)), ink);
                DrawRect(new Rect2(at + new Vector2(-6f, -2.5f), new Vector2(3f, 5f)), ink);
                break;
            case FightAccess.Refused:
                DrawLine(at - new Vector2(5.5f, 5.5f), at + new Vector2(5.5f, 5.5f), ink, 4f, true);
                DrawLine(at + new Vector2(-5.5f, 5.5f), at + new Vector2(5.5f, -5.5f), ink, 4f, true);
                break;
            default:
                DrawArc(at + new Vector2(0f, -2f), 4.2f, Mathf.Pi, Mathf.Tau, 16, ink, 2.6f, true);
                DrawRect(new Rect2(at + new Vector2(-6.5f, -2f), new Vector2(13f, 9f)), ink);
                DrawCircle(at + new Vector2(0f, 2.2f), 1.8f, color);
                break;
        }
    }

    private void DrawCaption(string text, Color color)
    {
        const int Size = 19;
        text = GameTranslation.Say(text);
        Font font = GetThemeDefaultFont();
        float width = font.GetStringSize(text, HorizontalAlignment.Left, -1f, Size).X;
        // Au-dessus : en dessous, le cercle de la touche à maintenir le recouvrirait.
        var at = new Vector2(-width / 2f, -Radius - 16f);
        DrawStringOutline(font, at, text, HorizontalAlignment.Left, -1f, Size, 8, Inks.Outline);
        DrawString(font, at, text, HorizontalAlignment.Left, -1f, Size, color);
    }
}
