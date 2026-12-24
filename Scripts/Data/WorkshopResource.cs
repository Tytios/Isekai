using System.Linq;
using Godot;
using Isekai.Simulation.Living;

namespace Isekai.Data;

/// <summary>Un artisan de village : ce qu'il fabrique, et ce qu'il lui faut pour cela.</summary>
[GlobalClass]
public partial class WorkshopResource : Resource
{
    /// <summary>Comment il signe ses annonces à la guilde (« Garrun, maître fondeur »).</summary>
    [Export]
    public string Who { get; set; } = string.Empty;

    [Export]
    public string OutputId { get; set; } = string.Empty;

    [Export(PropertyHint.Range, "1,20")]
    public int Count { get; set; } = 1;

    [Export]
    public Godot.Collections.Dictionary<string, int> Inputs { get; set; } = new();

    /// <summary>Fournées par jour, s'il ne manque de rien.</summary>
    [Export(PropertyHint.Range, "0.1,4,0.1")]
    public float PerDay { get; set; } = 1f;

    public Workshop ToWorkshop() => new(Who, OutputId, Count, Inputs.ToDictionary(i => i.Key, i => i.Value), PerDay);
}
