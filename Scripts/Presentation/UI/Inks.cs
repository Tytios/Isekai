using Godot;

namespace Isekai.Presentation.UI;

/// <summary>
/// Couleurs de l'interface (charte graphique §2). « Page » : encres sur la feuille du carnet ;
/// « Leather » : textes clairs sur le cuir ou directement sur le monde. Le bleu n'y est pas : il est
/// réservé à la magie.
/// </summary>
public static class Inks
{
    // Sur le papier.
    public static readonly Color Page = new(0.16f, 0.095f, 0.055f);
    public static readonly Color PageFaded = new(0.40f, 0.30f, 0.21f);
    public static readonly Color PageGood = new(0.13f, 0.34f, 0.12f);
    public static readonly Color PageBad = new(0.60f, 0.10f, 0.07f);
    public static readonly Color PageOchre = new(0.52f, 0.27f, 0.03f);

    // Sur le cuir et sur le monde.
    public static readonly Color Cream = new(0.95f, 0.89f, 0.77f);
    public static readonly Color Straw = new(1f, 0.80f, 0.42f);
    public static readonly Color Blood = new(0.86f, 0.24f, 0.19f);
    public static readonly Color Moss = new(0.60f, 0.72f, 0.36f);

    /// <summary>Contour des textes posés sur le monde.</summary>
    public static readonly Color Outline = new(0.06f, 0.035f, 0.02f, 0.92f);

    /// <summary>Fond d'une jauge.</summary>
    public static readonly Color Hollow = new(0.06f, 0.035f, 0.02f, 0.85f);

    /// <summary>Magie, et rien d'autre.</summary>
    public static readonly Color Magic = new(0.30f, 0.68f, 1f);

    /// <summary>Couleur de texte (une teinte ne marche que sur du blanc : sur l'encre, elle disparaît).</summary>
    public static Label Tint(this Label label, Color color)
    {
        label.AddThemeColorOverride("font_color", color);
        return label;
    }
}

/// <summary>
/// Réchauffe à l'affichage les illustrations au fond bleu nuit, pour qu'elles tiennent sur le papier
/// et le cuir. Celles de la magie gardent leur bleu. Les images elles-mêmes ne changent pas.
/// </summary>
public static class WarmArt
{
    private static ShaderMaterial? _art;
    private static ShaderMaterial? _icon;

    /// <summary>Portraits et illustrations de cartes.</summary>
    /// <param name="magic">Carte de magie : rien ne change.</param>
    public static Material? Art(bool magic = false) => magic ? null : _art ??= Make(false);

    /// <summary>Icônes d'objets : seul le fond sombre change.</summary>
    public static Material Icon => _icon ??= Make(true);

    private static ShaderMaterial Make(bool onlyDark)
    {
        var material = new ShaderMaterial { Shader = GD.Load<Shader>("res://Assets/Shaders/warm_art.gdshader") };
        material.SetShaderParameter("only_dark", onlyDark);
        return material;
    }
}
