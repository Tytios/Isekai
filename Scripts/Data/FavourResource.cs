using System.Linq;
using Godot;
using Isekai.Simulation.Town;

namespace Isekai.Data;

/// <summary>Une petite suite de services demandée par un habitant revenu (voir <see cref="Favours"/>).</summary>
[GlobalClass]
public partial class FavourResource : Resource
{
    [Export]
    public string Id { get; set; } = string.Empty;

    /// <summary>L'habitant.</summary>
    [Export]
    public string Who { get; set; } = string.Empty;

    [Export]
    public string Title { get; set; } = string.Empty;

    [Export]
    public Godot.Collections.Array<FavourStepResource> Steps { get; set; } = new();

    /// <summary>Ce qu'il dit ensuite, pour toujours.</summary>
    [Export]
    public string[] After { get; set; } = System.Array.Empty<string>();

    /// <summary>Une fois fini, le héros a sa chambre à l'auberge du village, sans payer.</summary>
    [Export]
    public bool GivesBed { get; set; }

    public FavourPlan ToPlan() => new(Id, Who, Steps.Select(s => s.ToStep()).ToList());
}
