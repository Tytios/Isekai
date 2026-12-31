using Godot;
using Isekai.Core;

namespace Isekai.Presentation.UI;

/// <summary>
/// Le bruit que fait le héros, près d'une bête ou d'un garde : une oreille et trois ondes, dehors comme sous terre (demande de
/// l'auteur, 31/12/2026). Rouge : quelqu'un l'entend. Tant qu'il est debout, la touche pour s'accroupir est écrite à côté.
/// </summary>
public partial class NoiseSign : Control
{
    private int _waves;
    private bool _heard;
    private bool _low;
    private float _shown;

    public NoiseSign()
    {
        CustomMinimumSize = Size = new Vector2(300f, 40f);
        MouseFilter = MouseFilterEnum.Ignore;
        Modulate = Modulate with { A = 0f };
    }

    /// <summary>Se voit-il, ou va-t-il se voir ?</summary>
    public bool Wanted { get; private set; }

    /// <summary>Ondes allumées, de 0 (rien ne s'entend) à 3 (une course).</summary>
    public int Waves => _waves;

    /// <param name="wanted">Quelqu'un est assez près pour que cela compte.</param>
    /// <param name="waves">Force du bruit, de 0 à 3.</param>
    /// <param name="heard">Une créature au moins l'entend.</param>
    /// <param name="low">Le héros est accroupi.</param>
    public void Set(bool wanted, int waves, bool heard, bool low)
    {
        Wanted = wanted;
        if ((waves, heard, low) != (_waves, _heard, _low))
        {
            (_waves, _heard, _low) = (waves, heard, low);
            QueueRedraw();
        }
    }

    public override void _Process(double delta)
    {
        _shown = Mathf.MoveToward(_shown, Wanted ? 1f : 0f, (float)delta * 4f);
        Visible = _shown > 0f;
        Modulate = Modulate with { A = _shown };
    }

    public override void _Draw()
    {
        Color ink = _heard ? Inks.Ember : Inks.Halo;
        string text = _low ? string.Empty : GameTranslation.Say($"{InputActions.KeyOf(InputActions.Crouch)} : S'ACCROUPIR");
        Font font = GetThemeDefaultFont();
        float wide = 74f + (text.Length > 0 ? font.GetStringSize(text, fontSize: 17).X + 14f : 0f);
        DrawRect(new Rect2(0f, 0f, wide, 40f), new Color(0.03f, 0.06f, 0.13f, 0.82f));
        DrawRect(new Rect2(0f, 0f, wide, 40f), ink with { A = 0.5f }, filled: false, width: 1.5f);
        // L'oreille : un pavillon, un creux.
        DrawPolyline(new Vector2[] { new(13f, 17f), new(14f, 11f), new(19f, 8f), new(25f, 10f), new(27f, 16f), new(25f, 21f), new(22f, 25f), new(21f, 30f), new(17f, 32f), new(14f, 29f) }, ink, 2.6f, true);
        DrawPolyline(new Vector2[] { new(17f, 17f), new(19f, 13f), new(23f, 15f), new(20f, 21f) }, ink, 2f, true);
        for (int i = 0; i < 3; i++)
        {
            DrawArc(new Vector2(29f, 20f), 9f + (i * 8f), -0.75f, 0.75f, 12, i < _waves ? ink : ink with { A = 0.18f }, i < _waves ? 3.4f : 2f, true);
        }

        if (text.Length > 0)
        {
            DrawString(font, new Vector2(72f, 26f), text, fontSize: 17, modulate: Inks.Text);
        }
    }
}
