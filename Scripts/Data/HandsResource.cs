using Godot;

namespace Isekai.Data;

/// <summary>Modèles et couleurs des bras vus à la première personne (<c>Data/hands.tres</c>).</summary>
[GlobalClass]
public partial class HandsResource : Resource
{
    /// <summary>Main droite articulée ; ses poses sont des animations.</summary>
    [Export]
    public PackedScene Hand { get; set; } = null!;

    /// <summary>Du coude à l'épaule.</summary>
    [Export]
    public PackedScene UpperArm { get; set; } = null!;

    /// <summary>Avant-bras possibles ; le premier est celui du héros.</summary>
    [Export]
    public Godot.Collections.Array<PackedScene> Forearms { get; set; } = new();

    /// <summary>Étoffes des autres aventuriers.</summary>
    [Export]
    public Color[] Sleeves { get; set; } = System.Array.Empty<Color>();

    /// <summary>Peaux des autres aventuriers.</summary>
    [Export]
    public Color[] Skins { get; set; } = System.Array.Empty<Color>();

    [Export]
    public Shader SkinShader { get; set; } = null!;
}
