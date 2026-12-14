using Godot;
using Isekai.Simulation.Progression;

namespace Isekai.Data;

/// <summary>Carte hybride (§6, synergies) : débloquée quand deux familles atteignent un niveau.</summary>
[GlobalClass]
public partial class HybridCardResource : Resource
{
    [Export]
    public CardResource? Card { get; set; }

    [Export]
    public string FamilyA { get; set; } = string.Empty;

    [Export]
    public string FamilyB { get; set; } = string.Empty;

    /// <summary>Niveau de carte à atteindre dans chacune des deux familles.</summary>
    [Export(PropertyHint.Range, "1,10")]
    public int Level { get; set; } = 2;

    public HybridCard ToHybrid() => new(Card?.Id ?? string.Empty, FamilyA, FamilyB, Level);
}
