using Godot;

namespace Isekai.Data;

/// <summary>Tout ce que les tavernes peuvent accrocher ou entasser (<c>Data/Taverns/decor.tres</c>).</summary>
[GlobalClass]
public partial class DecorSetResource : Resource
{
    [Export]
    public Godot.Collections.Array<DecorItemResource> Items { get; set; } = new();
}
