using Godot;
using Isekai.Simulation.Combat;

namespace Isekai.Data;

/// <summary>Réglages d'équilibrage du combat (<c>Data/combat_rules.tres</c>).</summary>
[GlobalClass]
public partial class CombatRulesResource : Resource
{
    [Export(PropertyHint.Range, "1,12")]
    public int HandSize { get; set; } = 6;

    [Export(PropertyHint.Range, "1,6")]
    public int StepsPerDecisionPoint { get; set; } = 2;

    [Export(PropertyHint.Range, "0,0.2,0.01")]
    public float MoralePerLevel { get; set; } = 0.05f;

    [Export(PropertyHint.Range, "0,1,0.05")]
    public float MoraleCap { get; set; } = 0.3f;

    /// <summary>Rayon de l'extrait de terrain où se joue le combat (§8.1 : 7 à 10 cases… réduit pour le prototype).</summary>
    [Export(PropertyHint.Range, "3,12")]
    public int ArenaRadius { get; set; } = 5;

    public CombatRules ToRules() => new()
    {
        HandSize = HandSize,
        StepsPerDecisionPoint = StepsPerDecisionPoint,
        MoralePerLevel = MoralePerLevel,
        MoraleCap = MoraleCap,
    };
}
