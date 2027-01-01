using Godot;

namespace Isekai.Data;

/// <summary>Une branche d'un ordre (chapitre 1), dans <c>Data/Branches/*.tres</c> : une arme, et trois façons de la prouver.</summary>
[GlobalClass]
public partial class BranchResource : Resource
{
    /// <summary>Type d'arme, comme sur les cartes (« sword », « magic »…).</summary>
    [Export]
    public string Family { get; set; } = string.Empty;

    /// <summary>« à l'épée ».</summary>
    [Export]
    public string Name { get; set; } = string.Empty;

    /// <summary>Une condition par épreuve, dans l'ordre : de plus en plus dure.</summary>
    [Export]
    public Godot.Collections.Array<ClauseResource> Trials { get; set; } = new();
}
