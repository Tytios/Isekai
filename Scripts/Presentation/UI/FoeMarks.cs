using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Simulation.Combat;

namespace Isekai.Presentation.UI;

/// <summary>Un ennemi à ne pas perdre de vue.</summary>
/// <param name="Id">Son numéro dans le combat.</param>
/// <param name="Portrait">Son visage.</param>
/// <param name="Point">Où il est à l'écran.</param>
/// <param name="Behind">Il est derrière la caméra.</param>
/// <param name="Cells">Cases qui le séparent du héros.</param>
public readonly record struct FoeMark(int Id, Texture2D? Portrait, Vector2 Point, bool Behind, int Cells);

/// <summary>
/// Les ennemis hors de l'écran (demande de l'auteur, 31/12/2026) : leur visage au bord, une flèche vers eux, et la distance en
/// cases. Un clic tourne la vue vers eux. Rien ne s'affiche quand on les voit tous.
/// </summary>
public partial class FoeMarks : Control
{
    private const float Radius = 32f;
    private const float Gap = (Radius * 2f) + 20f;

    private readonly List<(FoeMark Foe, Vector2 At, float Angle)> _shown = new();

    public FoeMarks()
    {
        SetAnchorsPreset(LayoutPreset.FullRect);
        MouseDefaultCursorShape = CursorShape.PointingHand;
    }

    /// <summary>Le joueur veut voir celui-ci.</summary>
    public event Action<int>? Chosen;

    /// <summary>Combien d'ennemis sont au bord en ce moment.</summary>
    public int Count => _shown.Count;

    public void Choose(int id) => Chosen?.Invoke(id);

    public void Show(IEnumerable<FoeMark> foes)
    {
        int before = _shown.Count;
        _shown.Clear();
        // Ni sur les cadres du haut, ni sur la main : le repère reste cliquable.
        Vector2 corner = new(70f, 270f), opposite = Size - new Vector2(70f, 390f);
        foreach (FoeMark foe in foes)
        {
            if (ScreenEdge.Mark(new(foe.Point.X, foe.Point.Y), foe.Behind, new(Size.X, Size.Y), new(corner.X, corner.Y), new(opposite.X, opposite.Y)) is not { } mark)
            {
                continue;
            }

            var at = new Vector2(mark.At.X, mark.At.Y);
            // Deux du même côté : l'un à côté de l'autre, en glissant le long du bord.
            bool side = at.X <= corner.X + 1f || at.X >= opposite.X - 1f;
            for (int i = 0; i < 12 && _shown.Any(s => s.At.DistanceTo(at) < Gap - 1f); i++)
            {
                at = side ? at with { Y = at.Y + Gap > opposite.Y ? corner.Y : at.Y + Gap } : at with { X = at.X + Gap > opposite.X ? corner.X : at.X + Gap };
            }

            _shown.Add((foe, at, mark.Angle));
        }

        if (before > 0 || _shown.Count > 0)
        {
            QueueRedraw();
        }
    }

    public override bool _HasPoint(Vector2 point) => _shown.Any(s => s.At.DistanceTo(point) <= Radius + 6f);

    public override void _GuiInput(InputEvent inputEvent)
    {
        if (inputEvent is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click)
        {
            (FoeMark foe, _, _) = _shown.OrderBy(s => s.At.DistanceTo(click.Position)).First();
            AcceptEvent();
            Choose(foe.Id);
        }
    }

    public override void _Draw()
    {
        Font font = GetThemeDefaultFont();
        foreach ((FoeMark foe, Vector2 at, float angle) in _shown)
        {
            Vector2 way = Vector2.FromAngle(angle), across = way.Orthogonal();
            DrawColoredPolygon(new[] { at + (way * (Radius + 20f)), at + (way * (Radius + 3f)) + (across * 13f), at + (way * (Radius + 3f)) - (across * 13f) }, Inks.Ember);
            DrawCircle(at, Radius, new Color(0.03f, 0.06f, 0.13f, 0.92f));
            if (foe.Portrait is { } face)
            {
                DrawPortrait(this, face, at, Radius - 3f);
            }

            DrawArc(at, Radius, 0f, Mathf.Tau, 40, Inks.Ember, 3f, true);
            string cells = foe.Cells.ToString(System.Globalization.CultureInfo.InvariantCulture);
            Vector2 size = font.GetStringSize(cells, fontSize: 20);
            Vector2 badge = at + new Vector2(0f, Radius - 2f);
            DrawCircle(badge, 14f, Inks.Outline);
            DrawString(font, badge + new Vector2(-size.X / 2f, 7f), cells, fontSize: 20, modulate: Inks.Text);
        }
    }

    /// <summary>Le portrait, rogné en rond : un disque dont chaque point prend sa couleur dans l'image.</summary>
    public static void DrawPortrait(CanvasItem on, Texture2D face, Vector2 at, float radius, float alpha = 1f)
    {
        const int sides = 32;
        var points = new Vector2[sides];
        var uvs = new Vector2[sides];
        Vector2 size = face.GetSize();
        Vector2 part = size.X > size.Y ? new Vector2(size.Y / size.X, 1f) : new Vector2(1f, size.X / size.Y);
        for (int i = 0; i < sides; i++)
        {
            Vector2 spoke = Vector2.FromAngle(i * Mathf.Tau / sides);
            points[i] = at + (spoke * radius);
            uvs[i] = (Vector2.One * 0.5f) + (spoke * 0.5f * part);
        }

        on.DrawColoredPolygon(points, Colors.White with { A = alpha }, uvs, face);
    }
}
