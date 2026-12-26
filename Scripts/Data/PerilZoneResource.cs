using Godot;
using Isekai.Simulation.Hex;
using Isekai.Simulation.World;

namespace Isekai.Data;

/// <summary>Une zone périlleuse, sur la route de la capitale. Éditable dans <c>Data/Perils/*.tres</c>.</summary>
[GlobalClass]
public partial class PerilZoneResource : Resource
{
    /// <summary>Son nom, sur la carte et sur l'écriteau (provisoire : le lore viendra de l'auteur).</summary>
    [Export]
    public string Name { get; set; } = string.Empty;

    /// <summary>Ce que quelqu'un a ajouté au couteau sous le nom, sur l'écriteau.</summary>
    [Export]
    public string Warning { get; set; } = string.Empty;

    /// <summary>Dalle centrale, en coordonnées axiales (X = Q, Y = R).</summary>
    [Export]
    public Vector2I Cell { get; set; }

    [Export(PropertyHint.Range, "3,12")]
    public int Radius { get; set; } = 7;

    /// <summary>Ce qui couvre le sol.</summary>
    [Export]
    public HexFeature Feature { get; set; } = HexFeature.Trees;

    /// <summary>Niveaux en plus de ses bêtes.</summary>
    [Export(PropertyHint.Range, "0,10")]
    public int ExtraLevels { get; set; } = 1;

    /// <summary>Ambiance de l'image (voir <see cref="PlaceLookResource"/>).</summary>
    [Export]
    public string Look { get; set; } = string.Empty;

    public PerilZone ToZone() => new(Name, new HexCoord(Cell.X, Cell.Y), Radius, Feature, ExtraLevels);
}
