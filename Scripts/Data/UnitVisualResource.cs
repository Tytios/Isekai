using Godot;

namespace Isekai.Data;

/// <summary>
/// Apparence d'une unité (héros ou monstre) : modèle, échelle, animations, arme tenue.
/// Partagée par <see cref="HeroResource"/> et <see cref="MonsterResource"/> (composition).
/// </summary>
[GlobalClass]
public partial class UnitVisualResource : Resource
{
    [Export]
    public PackedScene? Model { get; set; }

    [Export(PropertyHint.Range, "0.05,5")]
    public float Scale { get; set; } = 1f;

    /// <summary>
    /// Fichiers dont on reprend les animations (même squelette que le modèle : voir Tools/blender/generer_personnages.py).
    /// Vide : on utilise les animations du modèle lui-même.
    /// </summary>
    [Export]
    public Godot.Collections.Array<PackedScene> AnimationSources { get; set; } = new();

    [Export]
    public string IdleAnimation { get; set; } = string.Empty;

    [Export]
    public string WalkAnimation { get; set; } = string.Empty;

    [Export]
    public string HitAnimation { get; set; } = string.Empty;

    [Export]
    public string DeathAnimation { get; set; } = string.Empty;

    /// <summary>
    /// Recoloration de matériaux du modèle, par nom de matériau (ex. « Green_Main » → vert gelée).
    /// Utile quand un modèle libre a des couleurs trop sombres pour notre éclairage.
    /// </summary>
    [Export]
    public Godot.Collections.Dictionary<string, Color> MaterialColors { get; set; } = new();

    /// <summary>Arme tenue en main (facultatif).</summary>
    [Export]
    public PackedScene? Weapon { get; set; }

    /// <summary>Os du squelette auquel accrocher l'arme.</summary>
    [Export]
    public string WeaponBone { get; set; } = "handslot.r";

    /// <summary>Couleur des éclats à l'impact d'un coup (étincelles, gouttes de gelée…), §4.1.</summary>
    [ExportGroup("Ressenti")]
    [Export]
    public Color ImpactColor { get; set; } = new(1f, 0.93f, 0.78f);

    /// <summary>Corps mou (gelée) : son d'impact « humide » au lieu d'un choc.</summary>
    [Export]
    public bool Squishy { get; set; }

    /// <summary>Hauteur des sons de la créature (moins de 1 = plus grave, pour les grosses bêtes).</summary>
    [Export(PropertyHint.Range, "0.5,2,0.05")]
    public float SoundPitch { get; set; } = 1f;

    /// <summary>Hauteur de l'étiquette (nom, PV) au-dessus de l'unité, en mètres.</summary>
    [Export]
    public float LabelHeight { get; set; } = 2.6f;
}
