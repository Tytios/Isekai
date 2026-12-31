using System.Collections.Generic;
using Godot;
using Isekai.Core;

namespace Isekai.Presentation.UI;

/// <summary>Une réserve du héros, telle que les menus la montrent.</summary>
/// <param name="Name">Son nom, court (« PV »).</param>
/// <param name="Color">Sa couleur, la même que dans le cadre du héros.</param>
/// <param name="Value">Ce qu'il en reste.</param>
/// <param name="Max">Ce qu'elle contient ; 0 : la barre reste pleine.</param>
/// <param name="Shown">Ce qui s'écrit à droite ; vide : « 12 / 27 ».</param>
public readonly record struct Vital(string Name, Color Color, double Value, double Max, string Shown = "");

/// <summary>
/// L'état du héros dans les menus, en barres (demande de l'auteur, 31/12/2026) : on voit d'un coup d'œil s'il manque de la vie,
/// et le chiffre reste écrit dans la barre pour qui le veut.
/// </summary>
public partial class VitalRow : HFlowContainer
{
    public VitalRow()
    {
        Alignment = AlignmentMode.Center;
        AddThemeConstantOverride("h_separation", 12);
        AddThemeConstantOverride("v_separation", 6);
    }

    public void Show(IReadOnlyList<Vital> vitals)
    {
        while (GetChildCount() > vitals.Count)
        {
            Node last = GetChild(GetChildCount() - 1);
            RemoveChild(last);
            last.QueueFree();
        }

        for (int i = 0; i < vitals.Count; i++)
        {
            if (i == GetChildCount())
            {
                AddChild(new Bar());
            }

            GetChild<Bar>(i).Set(vitals[i]);
        }
    }

    private sealed partial class Bar : Control
    {
        private const int TextSize = 16;
        private Vital _vital;

        public Bar()
        {
            CustomMinimumSize = new Vector2(196f, 26f);
            MouseFilter = MouseFilterEnum.Ignore;
        }

        public void Set(Vital vital)
        {
            _vital = vital;
            QueueRedraw();
        }

        public override void _Draw()
        {
            float full = _vital.Max <= 0 ? 1f : Mathf.Clamp((float)(_vital.Value / _vital.Max), 0f, 1f);
            DrawRect(new Rect2(Vector2.Zero, Size), Inks.Hollow);
            // Assombri : le texte clair doit se lire sur le plein comme sur le creux.
            DrawRect(new Rect2(2f, 2f, (Size.X - 4f) * full, Size.Y - 4f), _vital.Color.Darkened(0.42f));
            DrawRect(new Rect2(2f, Size.Y - 6f, (Size.X - 4f) * full, 4f), _vital.Color);
            DrawRect(new Rect2(Vector2.Zero, Size), _vital.Color with { A = 0.55f }, filled: false, width: 1.5f);
            Font font = GetThemeDefaultFont();
            string number = _vital.Shown.Length > 0 ? GameTranslation.Say(_vital.Shown) : $"{_vital.Value:0} / {_vital.Max:0}";
            Write(font, GameTranslation.Say(_vital.Name), 9f);
            Write(font, number, Size.X - 9f - font.GetStringSize(number, fontSize: TextSize).X);
        }

        private void Write(Font font, string text, float x)
        {
            var at = new Vector2(x, (Size.Y * 0.5f) + 5f);
            DrawStringOutline(font, at, text, fontSize: TextSize, size: 5, modulate: Inks.Outline);
            DrawString(font, at, text, fontSize: TextSize, modulate: Inks.Text);
        }
    }
}
