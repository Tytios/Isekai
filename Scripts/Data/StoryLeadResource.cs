using System.Linq;
using Godot;
using Isekai.Simulation.Town;

namespace Isekai.Data;

/// <summary>Une piste d'enquête : quelqu'un qui sait quelque chose, ou un endroit à regarder.</summary>
[GlobalClass]
public partial class StoryLeadResource : Resource
{
    [Export]
    public string Id { get; set; } = string.Empty;

    /// <summary>Pour le carnet, tant qu'elle n'est pas suivie (« Parler à Bram »).</summary>
    [Export]
    public string Goal { get; set; } = string.Empty;

    /// <summary>Qui interroger (vide : un endroit, voir <see cref="Scene"/>).</summary>
    [Export]
    public string Villager { get; set; } = string.Empty;

    /// <summary>Sujet à aborder avec lui.</summary>
    [Export]
    public string Topic { get; set; } = string.Empty;

    [Export]
    public StorySceneResource? Scene { get; set; }

    /// <summary>Ce qu'on entend, ou ce qu'on voit.</summary>
    [Export(PropertyHint.MultilineText)]
    public string Text { get; set; } = string.Empty;

    /// <summary>Ce que le héros en retient : c'est avec ces lignes qu'on trouve.</summary>
    [Export(PropertyHint.MultilineText)]
    public string Note { get; set; } = string.Empty;

    /// <summary>Ne se montre qu'après l'une de ces pistes ou l'un de ces choix.</summary>
    [Export]
    public string[] After { get; set; } = System.Array.Empty<string>();

    public StoryLeadPlan ToPlan() => new(Id, After.ToList());
}
