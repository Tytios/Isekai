using Godot;

namespace Isekai.Data;

/// <summary>Ambiance à une heure donnée ; le jeu passe en douceur de l'une à la suivante.</summary>
[GlobalClass]
public partial class SkyMoodResource : Resource
{
    [Export(PropertyHint.Range, "0,24,0.1")]
    public float Hour { get; set; }

    /// <summary>Couleur et force du soleil (ou de la lune).</summary>
    [Export]
    public Color LightColor { get; set; } = Colors.White;

    [Export]
    public float LightEnergy { get; set; } = 1f;

    /// <summary>Lumière diffuse : ce qu'on voit dans les ombres.</summary>
    [Export]
    public Color AmbientColor { get; set; } = Colors.White;

    [Export]
    public float AmbientEnergy { get; set; } = 0.5f;

    [Export]
    public Color SkyTop { get; set; } = Colors.SkyBlue;

    [Export]
    public Color SkyHorizon { get; set; } = Colors.White;

    /// <summary>Brume : au loin, et sur les terres inconnues (brouillard de guerre).</summary>
    [Export]
    public Color MistColor { get; set; } = Colors.Gray;

    [Export(PropertyHint.Range, "0,0.1,0.001")]
    public float MistDensity { get; set; } = 0.01f;

    [Export]
    public float Exposure { get; set; } = 1f;

    /// <summary>Lampadaires, torches, fenêtres : 0 éteints, 1 allumés.</summary>
    [Export(PropertyHint.Range, "0,1")]
    public float Lamps { get; set; }

    /// <summary>Lucioles et feux follets : 0 aucun, 1 pleine nuit.</summary>
    [Export(PropertyHint.Range, "0,1")]
    public float Fireflies { get; set; }

    /// <summary>Étalonnage : teinte donnée aux ombres et aux lumières.</summary>
    [Export]
    public Color ShadowTint { get; set; } = new(0.5f, 0.5f, 0.5f);

    [Export]
    public Color HighlightTint { get; set; } = new(0.5f, 0.5f, 0.5f);

    /// <summary>Vivacité des couleurs : 0,92 la nuit, davantage en plein jour.</summary>
    [Export(PropertyHint.Range, "0,2,0.01")]
    public float Saturation { get; set; } = 0.92f;

    /// <summary>Ambiance intermédiaire entre celle-ci et <paramref name="next"/>.</summary>
    public SkyMoodResource Blend(SkyMoodResource next, float t) => new()
    {
        LightColor = LightColor.Lerp(next.LightColor, t),
        LightEnergy = Mathf.Lerp(LightEnergy, next.LightEnergy, t),
        AmbientColor = AmbientColor.Lerp(next.AmbientColor, t),
        AmbientEnergy = Mathf.Lerp(AmbientEnergy, next.AmbientEnergy, t),
        SkyTop = SkyTop.Lerp(next.SkyTop, t),
        SkyHorizon = SkyHorizon.Lerp(next.SkyHorizon, t),
        MistColor = MistColor.Lerp(next.MistColor, t),
        MistDensity = Mathf.Lerp(MistDensity, next.MistDensity, t),
        Exposure = Mathf.Lerp(Exposure, next.Exposure, t),
        Lamps = Mathf.Lerp(Lamps, next.Lamps, t),
        Fireflies = Mathf.Lerp(Fireflies, next.Fireflies, t),
        ShadowTint = ShadowTint.Lerp(next.ShadowTint, t),
        HighlightTint = HighlightTint.Lerp(next.HighlightTint, t),
        Saturation = Mathf.Lerp(Saturation, next.Saturation, t),
    };
}
