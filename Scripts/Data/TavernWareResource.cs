using Godot;

namespace Isekai.Data;

/// <summary>
/// La vaisselle et les objets communs à toutes les salles où l'on boit : ce qui se pose sur une table,
/// et ce qui se prend en main pour s'en servir (<c>Data/Taverns/ware.tres</c>).
/// </summary>
[GlobalClass]
public partial class TavernWareResource : Resource
{
    /// <summary>Plats et chopes, pleins et vides, par nom (voir <c>HallCrowd.ModelOf</c>), et le gobelet de la bouteille.</summary>
    [Export]
    public Godot.Collections.Dictionary<string, PackedScene> Dishes { get; set; } = new();

    /// <summary>Ce que les clients posent à côté d'eux, par nom de <c>Belonging</c>.</summary>
    [Export]
    public Godot.Collections.Dictionary<string, PackedScene> Belongings { get; set; } = new();

    /// <summary>Ce qui se tient en main : « mug », « goblet », « bottle », « spoon », « drumstick », « rag », « cloth ».</summary>
    [Export]
    public Godot.Collections.Dictionary<string, PackedScene> Held { get; set; } = new();

    /// <summary>Apparences de ceux qui boivent seuls, encapuchonnés.</summary>
    [Export]
    public Godot.Collections.Array<UnitVisualResource> Loners { get; set; } = new();

    /// <summary>Ce qui se crie pendant une bagarre.</summary>
    [Export]
    public BrawlLinesResource? Brawl { get; set; }
}
