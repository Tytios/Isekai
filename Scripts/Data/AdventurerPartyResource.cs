using Godot;

namespace Isekai.Data;

/// <summary>
/// Un groupe d'aventuriers qui parcourt le monde : il chasse les monstres, visite les ruines et
/// revient se soigner au camp (notes de conception §9, vie du monde).
/// </summary>
[GlobalClass]
public partial class AdventurerPartyResource : Resource
{
    [Export]
    public string Name { get; set; } = string.Empty;

    [Export]
    public Godot.Collections.Array<AdventurerResource> Members { get; set; } = new();

    /// <summary>Caractère du groupe : serviable, opportuniste ou réservé (décide s'il vient aider).</summary>
    [Export]
    public Isekai.Simulation.World.PartyTemper Temper { get; set; }

    /// <summary>Case de départ, en coordonnées axiales (X = Q, Y = R) ; il y revient après une défaite.</summary>
    [Export]
    public Vector2I Start { get; set; }

    /// <summary>Distance à laquelle le groupe repère un monstre à chasser, en grandes dalles.</summary>
    [Export(PropertyHint.Range, "1,20")]
    public int HuntRange { get; set; } = 5;

    /// <summary>Délai (s) avant qu'un groupe anéanti soit remplacé par un nouveau, au départ.</summary>
    [Export(PropertyHint.Range, "5,600")]
    public float RespawnDelay { get; set; } = 90f;
}
