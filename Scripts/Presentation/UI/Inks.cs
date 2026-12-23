using Godot;

namespace Isekai.Presentation.UI;

/// <summary>
/// Couleurs de l'interface (charte graphique §2) : encres lumineuses sur parchemin de nuit. Les mêmes
/// servent sur les fenêtres et directement sur le monde.
/// </summary>
public static class Inks
{
    /// <summary>Texte courant (Brume).</summary>
    public static readonly Color Text = new(0.863f, 0.902f, 0.949f);

    /// <summary>Aides et légendes (Cendre).</summary>
    public static readonly Color Faded = new(0.60f, 0.67f, 0.77f);

    /// <summary>Fait, prêt, appris.</summary>
    public static readonly Color Good = new(0.45f, 0.95f, 0.60f);

    /// <summary>Manque, refus, danger (Braise).</summary>
    public static readonly Color Ember = new(1f, 0.302f, 0.369f);

    /// <summary>Récompenses et prix (Or).</summary>
    public static readonly Color Gold = new(1f, 0.784f, 0.341f);

    /// <summary>Bleu d'éveil : la lueur des parchemins, la progression, les points de décision.</summary>
    public static readonly Color Awakening = new(0.247f, 0.663f, 1f);

    /// <summary>Survol, choix, visée (Halo).</summary>
    public static readonly Color Halo = new(0.498f, 0.816f, 1f);

    /// <summary>Rare ou menaçant (Améthyste).</summary>
    public static readonly Color Amethyst = new(0.62f, 0.44f, 1f);

    public static readonly Color Stamina = new(0.42f, 0.86f, 0.62f);

    /// <summary>Contour des textes posés sur le monde.</summary>
    public static readonly Color Outline = new(0.027f, 0.04f, 0.07f, 0.92f);

    /// <summary>Fond d'une jauge.</summary>
    public static readonly Color Hollow = new(0.03f, 0.04f, 0.08f, 0.9f);

    /// <summary>Couleur de texte.</summary>
    public static Label Tint(this Label label, Color color)
    {
        label.AddThemeColorOverride("font_color", color);
        return label;
    }
}
