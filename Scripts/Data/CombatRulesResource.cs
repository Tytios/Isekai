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

    /// <summary>Moral perdu par chaque allié quand un combattant tombe (moral dynamique, §7.9).</summary>
    [ExportGroup("Moral dynamique")]
    [Export(PropertyHint.Range, "0,1,0.05")]
    public float AllyFallenMorale { get; set; } = 0.1f;

    /// <summary>Moral perdu par la meute quand son chef tombe.</summary>
    [Export(PropertyHint.Range, "0,1,0.05")]
    public float LeaderFallenMorale { get; set; } = 0.3f;

    [Export(PropertyHint.Range, "0,1,0.05")]
    public float KillMorale { get; set; } = 0.05f;

    [Export(PropertyHint.Range, "0,1,0.05")]
    public float LowHealthRatio { get; set; } = 0.3f;

    [Export(PropertyHint.Range, "0,1,0.05")]
    public float LowHealthMorale { get; set; } = 0.1f;

    /// <summary>À ce moral ou en dessous, un monstre capable de fuir cherche à le faire.</summary>
    [Export(PropertyHint.Range, "-1,0,0.05")]
    public float MoraleBreakThreshold { get; set; } = -0.25f;

    /// <summary>Cases de portée en plus par niveau de surplomb pour les tirs (en moins vers le haut), §7.5.</summary>
    [Export(PropertyHint.Range, "0,3")]
    public int HeightRangeBonus { get; set; } = 1;

    /// <summary>Dégâts en plus par niveau de surplomb, §7.5.</summary>
    [Export(PropertyHint.Range, "0,5")]
    public int HeightDamageBonus { get; set; } = 1;

    /// <summary>Rayon de l'extrait de terrain où se joue le combat (§8.1 : 7 à 10 cases… réduit pour le prototype).</summary>
    [ExportGroup("Terrain")]
    [Export(PropertyHint.Range, "3,12")]
    public int ArenaRadius { get; set; } = 5;

    /// <summary>Phase de préparation avant le premier tour (choix de la case de départ).</summary>
    [ExportGroup("Temps")]
    [Export(PropertyHint.Range, "5,120,1,suffix:s")]
    public float PreparationSeconds { get; set; } = 30f;

    /// <summary>Sablier : secondes apportées par chaque tour du joueur.</summary>
    [Export(PropertyHint.Range, "5,120,1,suffix:s")]
    public float TurnSeconds { get; set; } = 30f;

    /// <summary>Sablier : temps maximal d'un tour, report compris.</summary>
    [Export(PropertyHint.Range, "5,300,1,suffix:s")]
    public float MaxTurnSeconds { get; set; } = 60f;

    public CombatRules ToRules() => new()
    {
        HandSize = HandSize,
        StepsPerDecisionPoint = StepsPerDecisionPoint,
        MoralePerLevel = MoralePerLevel,
        MoraleCap = MoraleCap,
        AllyFallenMorale = AllyFallenMorale,
        LeaderFallenMorale = LeaderFallenMorale,
        KillMorale = KillMorale,
        LowHealthRatio = LowHealthRatio,
        LowHealthMorale = LowHealthMorale,
        MoraleBreakThreshold = MoraleBreakThreshold,
        HeightRangeBonus = HeightRangeBonus,
        HeightDamageBonus = HeightDamageBonus,
        PreparationSeconds = PreparationSeconds,
        TurnSeconds = TurnSeconds,
        MaxTurnSeconds = System.Math.Max(TurnSeconds, MaxTurnSeconds),
    };
}
