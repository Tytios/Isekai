using Godot;

namespace Isekai.Data;

/// <summary>Un objet du sac (matériau de butin…), éditable dans <c>Data/Items/*.tres</c>.</summary>
[GlobalClass]
public partial class ItemResource : Resource
{
    [Export]
    public string Id { get; set; } = string.Empty;

    [Export]
    public string Name { get; set; } = string.Empty;

    [Export(PropertyHint.MultilineText)]
    public string Description { get; set; } = string.Empty;

    /// <summary>Icône carrée (<c>Assets/Textures/Items/</c>).</summary>
    [Export]
    public Texture2D? Icon { get; set; }

    /// <summary>Prix de rachat chez le marchand, en couronnes (0 : il n'en veut pas).</summary>
    [Export(PropertyHint.Range, "0,10000")]
    public int Price { get; set; }
}
