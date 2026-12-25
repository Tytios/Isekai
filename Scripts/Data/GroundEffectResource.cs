using Godot;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Combat;

namespace Isekai.Data;

/// <summary>Effet « Sol » : feu, glace ou toile autour de la cible, ou du lanceur sans cible (§7.14).</summary>
[GlobalClass]
public partial class GroundEffectResource : CardEffectResource
{
    [Export]
    public GroundKind Kind { get; set; } = GroundKind.Fire;

    /// <summary>Rayon, en cases (0 : la seule case de la cible).</summary>
    [Export(PropertyHint.Range, "0,3")]
    public int Radius { get; set; }

    public override ICardEffect ToEffect(int level) => new GroundEffect(Kind, Radius);
}
