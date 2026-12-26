using System.Linq;
using Godot;
using Isekai.Simulation.Town;

namespace Isekai.Data;

/// <summary>Une histoire en plusieurs étapes, avec ses choix et leurs suites (notes de conception §10.11).</summary>
[GlobalClass]
public partial class TaleResource : Resource
{
    private StoryPlan? _plan;

    [Export]
    public string Id { get; set; } = string.Empty;

    [Export]
    public string Title { get; set; } = string.Empty;

    [Export]
    public AdventurerRank MinRank { get; set; } = AdventurerRank.F;

    /// <summary>Village où elle se passe.</summary>
    [Export]
    public string Village { get; set; } = string.Empty;

    /// <summary>Ce qu'un voisin en dit avant qu'elle commence : c'est ainsi qu'on apprend qui va voir.</summary>
    [Export]
    public string[] Whispers { get; set; } = System.Array.Empty<string>();

    [Export]
    public Godot.Collections.Array<StoryStepResource> Steps { get; set; } = new();

    [Export]
    public Godot.Collections.Array<StoryEchoResource> Echoes { get; set; } = new();

    public StoryPlan Plan => _plan ??= new StoryPlan(Id, MinRank, Steps.Select(s => s.ToPlan()).ToList());
}
