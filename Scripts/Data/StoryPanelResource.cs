using Godot;

namespace Isekai.Data;

/// <summary>Un moment de l'histoire : son dessin s'il en a un, sa place dans la page et ce qui s'y raconte.</summary>
[GlobalClass]
public partial class StoryPanelResource : Resource
{
    /// <summary>Dessin de la case ; sans dessin, le sceau de lumière accompagne la phrase.</summary>
    [Export]
    public Texture2D? Image { get; set; }

    /// <summary>Texte dit pendant que la case est au premier plan.</summary>
    [Export(PropertyHint.MultilineText)]
    public string Text { get; set; } = string.Empty;

    /// <summary>Place dans la page (0 à 1 : coin haut gauche, puis taille).</summary>
    [Export]
    public Rect2 Frame { get; set; } = new(0f, 0f, 1f, 1f);

    /// <summary>Point du dessin gardé au centre quand il est plus grand que la case (0 à 1).</summary>
    [Export]
    public Vector2 Focus { get; set; } = new(0.5f, 0.5f);

    /// <summary>Lent mouvement de l'image : agrandissement au début et à la fin.</summary>
    [Export]
    public Vector2 Zoom { get; set; } = new(1.02f, 1.12f);

    /// <summary>Lueur du bord : grise dans la première vie, bleue pour l'entité, ambre pour la famille.</summary>
    [Export]
    public Color Accent { get; set; } = new(0.45f, 0.5f, 0.58f);
}
