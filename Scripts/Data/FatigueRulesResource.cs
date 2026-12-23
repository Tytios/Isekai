using Godot;
using Isekai.Simulation.Progression;

namespace Isekai.Data;

/// <summary>Réglages de la fatigue (§7.8) : <c>Data/fatigue_rules.tres</c>.</summary>
[GlobalClass]
public partial class FatigueRulesResource : Resource
{
    [ExportGroup("Barre d'endurance")]
    [Export(PropertyHint.Range, "10,500")]
    public int MaxStamina { get; set; } = 100;

    /// <summary>En dessous : fatigue moyenne (PD réduits, marche plus lente).</summary>
    [Export(PropertyHint.Range, "0,500")]
    public int TiredBelow { get; set; } = 60;

    /// <summary>En dessous : fatigue forte (cartes Épuisement à chaque combat).</summary>
    [Export(PropertyHint.Range, "0,500")]
    public int WearyBelow { get; set; } = 30;

    [ExportGroup("Coûts")]
    [Export(PropertyHint.Range, "0,50")]
    public int CombatCost { get; set; } = 3;

    [Export(PropertyHint.Range, "0,20")]
    public int CardPlayedCost { get; set; } = 2;

    [Export(PropertyHint.Range, "1,20")]
    public int CombatStepsPerPoint { get; set; } = 2;

    [Export(PropertyHint.Range, "0,50")]
    public int FleeCost { get; set; } = 8;

    [Export(PropertyHint.Range, "1,100")]
    public int ExplorationStepsPerPoint { get; set; } = 8;

    [ExportGroup("Effets")]
    [Export(PropertyHint.Range, "0,10")]
    public int TiredDecisionPointPenalty { get; set; } = 2;

    [Export(PropertyHint.Range, "0.1,1,0.05")]
    public float TiredWalkSpeedMultiplier { get; set; } = 0.75f;

    [Export(PropertyHint.Range, "0,6")]
    public int WearyExhaustionCards { get; set; } = 2;

    /// <summary>Carte de statut ajoutée au deck en fatigue forte.</summary>
    [Export]
    public CardResource? ExhaustionCard { get; set; }

    /// <summary>Le repos au campement remonte l'endurance jusqu'à ce niveau (moins bien que l'auberge).</summary>
    [ExportGroup("Repos")]
    [Export(PropertyHint.Range, "0,500")]
    public int CampRestStamina { get; set; } = 80;

    /// <summary>Vitesse du sprint, par rapport à la marche.</summary>
    [ExportGroup("Sprint")]
    [Export(PropertyHint.Range, "1,3,0.05")]
    public float SprintSpeedMultiplier { get; set; } = 1.7f;

    /// <summary>Durée d'un sprint à plein souffle, en secondes.</summary>
    [Export(PropertyHint.Range, "1,60,0.5")]
    public float SprintSeconds { get; set; } = 6f;

    [Export(PropertyHint.Range, "1,60,0.5")]
    public float BreathRecoverySeconds { get; set; } = 8f;

    /// <summary>Secondes de sprint pour 1 point d'endurance.</summary>
    [Export(PropertyHint.Range, "0.5,30,0.5")]
    public float SprintSecondsPerPoint { get; set; } = 3f;

    public SprintRules ToSprintRules() => new() { SpeedMultiplier = SprintSpeedMultiplier, Seconds = SprintSeconds, RecoverySeconds = BreathRecoverySeconds, SecondsPerStaminaPoint = SprintSecondsPerPoint };

    public FatigueRules ToRules() => new()
    {
        MaxStamina = MaxStamina,
        TiredBelow = TiredBelow,
        WearyBelow = WearyBelow,
        CombatCost = CombatCost,
        CardPlayedCost = CardPlayedCost,
        CombatStepsPerPoint = CombatStepsPerPoint,
        FleeCost = FleeCost,
        ExplorationStepsPerPoint = ExplorationStepsPerPoint,
        TiredDecisionPointPenalty = TiredDecisionPointPenalty,
        TiredWalkSpeedMultiplier = TiredWalkSpeedMultiplier,
        WearyExhaustionCards = WearyExhaustionCards,
        CampRestStamina = CampRestStamina,
    };
}
