using Godot;
using Isekai.Simulation.Town;

namespace Isekai.Data;

/// <summary>Un entraînement proposé au village (§4 : spécialisation), éditable dans <c>Data/Training/*.tres</c>.</summary>
[GlobalClass]
public partial class TrainingResource : Resource
{
    [Export]
    public string Id { get; set; } = string.Empty;

    [Export]
    public string Name { get; set; } = string.Empty;

    [Export(PropertyHint.MultilineText)]
    public string Description { get; set; } = string.Empty;

    [Export(PropertyHint.Range, "0,100000000,or_greater")]
    public int Price { get; set; } = 50;

    /// <summary>Rang d'aventurier requis (0 = F).</summary>
    [Export(PropertyHint.Range, "0,6")]
    public int MinRank { get; set; }

    /// <summary>Multiplicateur de la fatigue (0,75 : 25 % de moins).</summary>
    [Export(PropertyHint.Range, "0.2,1,0.05")]
    public float FatigueMultiplier { get; set; } = 1f;

    /// <summary>PD non dépensés gardés pour le tour suivant.</summary>
    [Export(PropertyHint.Range, "0,5")]
    public int KeptDecisionPoints { get; set; }

    public TrainingDefinition ToDefinition() => new(Id, Name, Price, MinRank, FatigueMultiplier, KeptDecisionPoints);
}
