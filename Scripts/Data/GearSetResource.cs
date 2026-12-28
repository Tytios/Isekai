using System.Linq;
using Godot;
using Isekai.Simulation.Progression;

namespace Isekai.Data;

/// <summary>Un ensemble de pièces (<c>Data/Sets/*.tres</c>) et ses deux bonus.</summary>
[GlobalClass]
public partial class GearSetResource : Resource
{
    [Export]
    public string Id { get; set; } = string.Empty;

    [Export]
    public string Name { get; set; } = string.Empty;

    [Export]
    public Godot.Collections.Array<ItemResource> Pieces { get; set; } = new();

    [Export]
    public Godot.Collections.Array<GearSetBonusResource> Bonuses { get; set; } = new();

    public GearSet ToSet() => new(Id, Pieces.Select(p => p.Id).ToList(), Bonuses.Select(b => b.ToBonus()).ToList());
}
