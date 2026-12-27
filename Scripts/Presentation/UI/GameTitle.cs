using Godot;

namespace Isekai.Presentation.UI;

/// <summary>
/// Le titre du jeu : le mot, et la balance qui le porte. Un fléau de lumière penche au-dessus des lettres ; d'un côté une
/// lueur, de l'autre un cercle vide. Rien ne le dit, on le comprendra plus tard (Docs/lore.md, §1).
/// </summary>
/// <remarks>Dessiné trait par trait plutôt qu'en image : net à toutes les tailles, et il bouge.</remarks>
public partial class GameTitle : Control
{
    /// <summary>Le nom du jeu : le même dans toutes les langues.</summary>
    public const string Word = "PONDERIS";

    /// <summary>Inclinaison la plus forte, en degrés : la balance hésite, elle ne bascule pas.</summary>
    private const float Sway = 2.3f;

    private const float BeamY = 26f;

    /// <summary>De combien le fléau dépasse le mot, de chaque côté.</summary>
    private const float Overhang = 62f;

    private const float ChainLength = 92f;

    private const float PanWidth = 27f;

    /// <summary>Largeur et force des traits superposés qui font la lueur, du halo au cœur.</summary>
    private static readonly (float Width, float Alpha)[] Glow = { (13f, 0.05f), (7f, 0.12f), (3.5f, 0.35f), (1.4f, 1f) };

    private Label _word = null!;
    private double _time;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        _word = new Label
        {
            Text = Word,
            ThemeTypeVariation = "TitleLabel",
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            AutoTranslateMode = AutoTranslateModeEnum.Disabled,
            ShowBehindParent = true,
        };
        _word.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_word);
    }

    public override void _Process(double delta)
    {
        _time += delta;
        QueueRedraw();
    }

    public override void _Draw()
    {
        float half = (_word.GetThemeFont("font").GetStringSize(Word, HorizontalAlignment.Left, -1, _word.GetThemeFontSize("font_size")).X * 0.5f) + Overhang;
        // Deux balancements qui ne tombent jamais ensemble : elle ne se répète pas, et ne s'arrête pas.
        float tilt = Mathf.DegToRad(Sway) * ((0.7f * Mathf.Sin((float)_time * 0.55f)) + (0.3f * Mathf.Sin(((float)_time * 0.93f) + 1.1f)));
        var pivot = new Vector2(Size.X * 0.5f, BeamY);
        Vector2 arm = Vector2.Right.Rotated(tilt) * half;

        Beam(pivot - arm, pivot + arm);
        Line(pivot + new Vector2(0f, -15f), pivot + new Vector2(0f, 24f), Inks.Halo, 0.9f);
        Diamond(pivot, 7f, Inks.Halo);

        // Les plateaux pendent droit, avec un léger retard sur le fléau.
        float drag = Mathf.Sin(((float)_time * 0.55f) - 0.6f) * 2.5f;
        Vector2 left = Pan(pivot - arm, drag), right = Pan(pivot + arm, drag);

        float breath = 0.85f + (0.15f * Mathf.Sin((float)_time * 1.7f));
        foreach ((float radius, float alpha) in new[] { (17f, 0.07f), (11f, 0.16f), (6.5f, 0.45f), (3.4f, 1f) })
        {
            DrawCircle(left + new Vector2(0f, -12f), radius * breath, Inks.Halo.Lerp(Colors.White, alpha) with { A = alpha });
        }

        // En face, la place de quelqu'un.
        for (int i = 0; i < Glow.Length; i++)
        {
            DrawArc(right + new Vector2(0f, -13f), 9f, 0f, Mathf.Tau, 28, Inks.Awakening with { A = Glow[i].Alpha * 0.7f }, Glow[i].Width * 0.7f, true);
        }
    }

    /// <summary>Le fléau : plus lumineux au milieu, il s'éteint un peu vers ses bouts.</summary>
    private void Beam(Vector2 from, Vector2 to)
    {
        Vector2 middle = (from + to) * 0.5f;
        foreach ((float width, float alpha) in Glow)
        {
            Color core = Inks.Halo.Lerp(Colors.White, alpha * 0.5f) with { A = alpha }, edge = Inks.Awakening with { A = alpha * 0.75f };
            DrawPolylineColors(new[] { from, middle, to }, new[] { edge, core, edge }, width, true);
        }
    }

    /// <returns>Le milieu du plateau.</returns>
    private Vector2 Pan(Vector2 hook, float drag)
    {
        Diamond(hook, 4f, Inks.Halo);
        Vector2 pan = hook + new Vector2(drag, ChainLength);
        var rim = new Vector2(PanWidth, 0f);
        Line(hook, pan - rim, Inks.Awakening, 0.55f);
        Line(hook, pan + rim, Inks.Awakening, 0.55f);
        foreach ((float width, float alpha) in Glow)
        {
            // Un arc creux : le plateau.
            DrawArc(pan + new Vector2(0f, -PanWidth * 0.9f), PanWidth * 1.345f, Mathf.DegToRad(42f), Mathf.DegToRad(138f), 14, Inks.Halo with { A = alpha }, width, true);
        }

        return pan;
    }

    private void Line(Vector2 from, Vector2 to, Color color, float strength)
    {
        foreach ((float width, float alpha) in Glow)
        {
            DrawLine(from, to, color with { A = alpha * strength }, width * 0.8f, true);
        }
    }

    private void Diamond(Vector2 at, float size, Color color)
    {
        DrawCircle(at, size * 1.9f, color with { A = 0.12f });
        DrawColoredPolygon(new[] { at + new Vector2(0f, -size), at + new Vector2(size * 0.7f, 0f), at + new Vector2(0f, size), at + new Vector2(-size * 0.7f, 0f) }, color.Lerp(Colors.White, 0.6f));
    }
}
