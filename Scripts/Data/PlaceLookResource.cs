using Godot;

namespace Isekai.Data;

/// <summary>L'air qu'a un lieu, par-dessus l'heure qu'il est : couleurs de l'image et liseré des personnages (§5.4).</summary>
[GlobalClass]
public partial class PlaceLookResource : Resource
{
    /// <summary>Nom donné par les fiches (donjon, village, zone) ou par le jeu (« wild », « woods », « room »).</summary>
    [Export]
    public string Id { get; set; } = string.Empty;

    /// <summary>Teinte ajoutée aux ombres et aux lumières (0,5 = rien).</summary>
    [Export]
    public Color ShadowTint { get; set; } = new(0.5f, 0.5f, 0.5f);

    [Export]
    public Color HighlightTint { get; set; } = new(0.5f, 0.5f, 0.5f);

    /// <summary>Force des couleurs, du contraste et des coins sombres (1 = celle du jeu).</summary>
    [Export]
    public float Saturation { get; set; } = 1f;

    [Export]
    public float Contrast { get; set; } = 1f;

    [Export]
    public float Vignette { get; set; } = 1f;

    /// <summary>Le contre-jour qui détache les personnages du décor.</summary>
    [Export]
    public Color RimColor { get; set; } = new(0.86f, 0.92f, 1f);

    [Export]
    public float RimEnergy { get; set; } = 1f;

    /// <summary>Un pas vers une autre ambiance : en marchant, on ne voit pas la bascule.</summary>
    public PlaceLookResource Toward(PlaceLookResource next, float t) => new()
    {
        Id = next.Id,
        ShadowTint = ShadowTint.Lerp(next.ShadowTint, t),
        HighlightTint = HighlightTint.Lerp(next.HighlightTint, t),
        Saturation = Mathf.Lerp(Saturation, next.Saturation, t),
        Contrast = Mathf.Lerp(Contrast, next.Contrast, t),
        Vignette = Mathf.Lerp(Vignette, next.Vignette, t),
        RimColor = RimColor.Lerp(next.RimColor, t),
        RimEnergy = Mathf.Lerp(RimEnergy, next.RimEnergy, t),
    };
}
