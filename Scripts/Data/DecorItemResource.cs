using Godot;
using Isekai.Simulation.Town;

namespace Isekai.Data;

/// <summary>Un objet de décor que les tavernes peuvent avoir au mur ou contre un mur.</summary>
[GlobalClass]
public partial class DecorItemResource : Resource
{
    [Export]
    public string Id { get; set; } = string.Empty;

    [Export]
    public PackedScene? Model { get; set; }

    [Export]
    public DecorTheme Theme { get; set; }

    /// <summary>Se pose au sol (sinon s'accroche).</summary>
    [Export]
    public bool OnFloor { get; set; }

    /// <summary>Largeur, en mètres.</summary>
    [Export(PropertyHint.Range, "0.1,4,0.05")]
    public float Width { get; set; } = 1f;

    /// <summary>Combien au plus dans une même salle.</summary>
    [Export(PropertyHint.Range, "1,6")]
    public int Max { get; set; } = 1;

    /// <summary>Pour un cadre : les tableaux possibles.</summary>
    [Export]
    public Godot.Collections.Array<Texture2D> Pictures { get; set; } = new();

    /// <summary>Ouverture du cadre, en mètres.</summary>
    [Export]
    public Vector2 Opening { get; set; }

    public DecorItem ToItem() => new(Id, Theme, OnFloor, Width, Max);
}
