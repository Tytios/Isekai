using Godot;
using Isekai.Simulation.Town;

namespace Isekai.Data;

/// <summary>L'épreuve d'un maître : le niveau et la pièce qu'il veut voir avant de prendre un élève.</summary>
[GlobalClass]
public partial class MasterTrialResource : Resource
{
    [Export]
    public Profession Profession { get; set; }

    [Export(PropertyHint.Range, "1,6")]
    public int MinLevel { get; set; } = 2;

    /// <summary>Pièce à présenter ; le maître la garde.</summary>
    [Export]
    public string ItemId { get; set; } = string.Empty;

    [Export(PropertyHint.Range, "1,10")]
    public int Count { get; set; } = 1;

    /// <summary>Ce que dit le maître avant d'avoir vu la pièce.</summary>
    [Export(PropertyHint.MultilineText)]
    public string Refusal { get; set; } = string.Empty;

    /// <summary>Ce qu'il dit en ouvrant son atelier.</summary>
    [Export(PropertyHint.MultilineText)]
    public string Welcome { get; set; } = string.Empty;

    public MasterTrial ToTrial() => new(Profession, MinLevel, ItemId, Count);
}
