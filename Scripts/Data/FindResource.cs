using Godot;
using Isekai.Simulation.World;

namespace Isekai.Data;

/// <summary>Une chose à portée de main sur certains terrains (pierre, branche, sable) : une carte jouable une fois.</summary>
[GlobalClass]
public partial class FindResource : Resource
{
    [Export]
    public CardResource? Card { get; set; }

    /// <summary>La chose posée sur sa case.</summary>
    [Export]
    public PackedScene? Model { get; set; }

    /// <summary>Terrains où on en trouve.</summary>
    [Export]
    public Godot.Collections.Array<ArenaPlace> Places { get; set; } = new();
}
