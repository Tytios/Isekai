using System.Linq;
using Godot;
using Isekai.Simulation.Town;

namespace Isekai.Data;

/// <summary>Une étape d'histoire : quelqu'un à qui parler, ou une petite scène quelque part dans le monde.</summary>
[GlobalClass]
public partial class StoryStepResource : Resource
{
    [Export]
    public string Id { get; set; } = string.Empty;

    /// <summary>À faire, pour le carnet (« Demander à Garin ce qu'est devenu Aubin »).</summary>
    [Export]
    public string Goal { get; set; } = string.Empty;

    /// <summary>L'habitant à qui parler (vide : un endroit, voir <see cref="Scene"/>).</summary>
    [Export]
    public string Villager { get; set; } = string.Empty;

    /// <summary>Sujet à aborder avec l'habitant (libellé du choix).</summary>
    [Export]
    public string Topic { get; set; } = string.Empty;

    [Export(PropertyHint.MultilineText)]
    public string Text { get; set; } = string.Empty;

    [ExportGroup("Endroit")]
    [Export]
    public StorySceneResource? Scene { get; set; }

    /// <summary>Espèce à vaincre avant de pouvoir choisir.</summary>
    [ExportGroup("Chasse")]
    [Export]
    public MonsterResource? Prey { get; set; }

    [Export(PropertyHint.Range, "0,20")]
    public int PreyCount { get; set; }

    /// <summary>Ce qu'on entend tant que la chasse n'est pas faite.</summary>
    [Export(PropertyHint.MultilineText)]
    public string Waiting { get; set; } = string.Empty;

    [ExportGroup("Choix")]
    [Export]
    public Godot.Collections.Array<StoryChoiceResource> Choices { get; set; } = new();

    public StoryStepPlan ToPlan() => new(Id, Choices.Select(c => c.ToPlan()).ToList()) { Prey = Prey?.Id ?? string.Empty, PreyCount = PreyCount };
}
