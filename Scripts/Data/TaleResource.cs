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

    /// <summary>Une enquête affichée à la guilde : elle n'avance que contrat en poche.</summary>
    [Export]
    public bool IsPosted { get; set; }

    /// <summary>Le fil du chapitre : son but reste à l'écran.</summary>
    [Export]
    public bool IsChapter { get; set; }

    /// <summary>Ne s'ouvre qu'après la première vraie mort du héros.</summary>
    [Export]
    public bool AfterLoss { get; set; }

    /// <summary>Les planches qui la referment.</summary>
    [Export]
    public StoryResource? Ending { get; set; }

    public StoryPlan Plan => _plan ??= new StoryPlan(Id, MinRank, Steps.Select(s => s.ToPlan()).ToList());
}
