using Godot;
using Isekai.Simulation.Living;

namespace Isekai.Data;

/// <summary>Un marchand itinérant : il va d'un village à l'autre avec sa carriole.</summary>
[GlobalClass]
public partial class PeddlerResource : Resource
{
    [Export]
    public string Id { get; set; } = string.Empty;

    [Export]
    public string Name { get; set; } = string.Empty;

    [Export]
    public UnitVisualResource? Visual { get; set; }

    /// <summary>Ce qu'il dit quand on l'arrête sur la route.</summary>
    [Export(PropertyHint.MultilineText)]
    public string[] Greetings { get; set; } = System.Array.Empty<string>();

    /// <summary>Ce qu'il raconte pendant une escorte.</summary>
    [Export(PropertyHint.MultilineText)]
    public string[] Chatter { get; set; } = System.Array.Empty<string>();

    /// <summary>Son mot d'adieu, à l'arrivée.</summary>
    [Export(PropertyHint.MultilineText)]
    public string Farewell { get; set; } = string.Empty;

    public Peddler ToPeddler() => new(Id, Name);
}
