using Godot;
using Isekai.Simulation.Combat;

namespace Isekai.Data;

/// <summary>Réglages d'équilibrage du combat (<c>Data/combat_rules.tres</c>).</summary>
[GlobalClass]
public partial class CombatRulesResource : Resource
{
    /// <summary>PD que coûte un changement d'arme, une fois par tour.</summary>
    [Export(PropertyHint.Range, "0,10")]
    public int SwapCost { get; set; } = 2;

    /// <summary>Dégâts en plus pour la première attaque après un changement d'arme.</summary>
    [Export(PropertyHint.Range, "0,10")]
    public int MomentumDamage { get; set; } = 2;

    [Export(PropertyHint.Range, "1,12")]
    public int HandSize { get; set; } = 6;

    /// <summary>Coup appuyé (§7.11 bis) : part des dégâts frappée en plus si on appuie au bon moment.</summary>
    [Export(PropertyHint.Range, "0,2")]
    public float PressShare { get; set; } = 0.3f;

    /// <summary>La même, au moment parfait.</summary>
    [Export(PropertyHint.Range, "0,2")]
    public float PerfectPressShare { get; set; } = 0.6f;

    /// <summary>Ce que les bêtes frappent en plus, en pour cent de leurs cartes (§7.1 ter).</summary>
    [Export(PropertyHint.Range, "0,200")]
    public int Ferocity { get; set; }

    /// <summary>Dégâts fixes ajoutés à chaque coup de bête : ils pèsent surtout au début.</summary>
    [Export(PropertyHint.Range, "0,5")]
    public int Bite { get; set; }

    /// <summary>Dégâts d'un coup critique (1,5 = moitié en plus).</summary>
    [Export(PropertyHint.Range, "1,4,0.1")]
    public float CritMultiplier { get; set; } = 1.5f;

    /// <summary>Dégâts en plus au premier tour quand le héros a frappé sans être vu, accroupi (0,2 = 20 %).</summary>
    [Export(PropertyHint.Range, "0,1,0.05")]
    public float SneakDamage { get; set; } = 0.2f;

    /// <summary>Tour après lequel toutes les attaques se renforcent à chaque tour (aucun combat sans fin).</summary>
    [Export(PropertyHint.Range, "3,50")]
    public int FuryAfterRound { get; set; } = 8;

    [Export(PropertyHint.Range, "1,10")]
    public int FuryPerRound { get; set; } = 2;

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

    /// <summary>Dégâts en plus au contact sur une cible prise en tenaille, §7.5 bis.</summary>
    [Export(PropertyHint.Range, "0,10")]
    public int PincerDamage { get; set; } = 2;

    /// <summary>Rayon de l'extrait de terrain où se joue le combat (§8.1 : 7 à 10 cases… réduit pour le prototype).</summary>
    [ExportGroup("Terrain")]
    [Export(PropertyHint.Range, "3,12")]
    public int ArenaRadius { get; set; } = 5;

    /// <summary>Choc contre un obstacle : ce minimum, ou la part des PV max qui suit.</summary>
    [ExportGroup("Terrain comme arme")]
    [Export(PropertyHint.Range, "0,20")]
    public int ShockDamage { get; set; } = 3;

    [Export(PropertyHint.Range, "0,0.5,0.01")]
    public float ShockRatio { get; set; } = 0.08f;

    /// <summary>PD pour renverser un rocher voisin ; il fait deux fois les dégâts d'un choc.</summary>
    [Export(PropertyHint.Range, "1,10")]
    public int ToppleCost { get; set; } = 3;

    /// <summary>Cases qu'il parcourt au plus.</summary>
    [Export(PropertyHint.Range, "1,6")]
    public int ToppleReach { get; set; } = 3;

    /// <summary>Chute, par niveau de butte.</summary>
    [Export(PropertyHint.Range, "0,20")]
    public int FallDamage { get; set; } = 3;

    [Export(PropertyHint.Range, "0,0.5,0.01")]
    public float FallRatio { get; set; } = 0.08f;

    /// <summary>Case en feu : en y entrant, et en y commençant son tour.</summary>
    [Export(PropertyHint.Range, "0,20")]
    public int FireDamage { get; set; } = 2;

    [Export(PropertyHint.Range, "0,0.5,0.01")]
    public float FireRatio { get; set; } = 0.05f;

    [Export(PropertyHint.Range, "1,10")]
    public int FireRounds { get; set; } = 2;

    [Export(PropertyHint.Range, "1,10")]
    public int IceRounds { get; set; } = 3;

    [Export(PropertyHint.Range, "1,10")]
    public int WebRounds { get; set; } = 4;

    /// <summary>Pas que coûte l'entrée dans une toile.</summary>
    [Export(PropertyHint.Range, "1,6")]
    public int WebSteps { get; set; } = 3;

    /// <summary>PD perdus au tour suivant par celui qu'on pousse à l'eau.</summary>
    [Export(PropertyHint.Range, "0,10")]
    public int SoakedDecisionPoints { get; set; } = 2;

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

    // ───── Ressenti (notes de conception §4.1) : réglages de l'affichage, pas des règles. ─────

    /// <summary>Arrêt sur image d'un petit coup.</summary>
    [ExportGroup("Ressenti")]
    [Export(PropertyHint.Range, "0,0.3,0.005,suffix:s")]
    public float MinHitstop { get; set; } = 0.05f;

    /// <summary>Arrêt sur image d'un coup énorme.</summary>
    [Export(PropertyHint.Range, "0,0.3,0.005,suffix:s")]
    public float MaxHitstop { get; set; } = 0.11f;

    /// <summary>Secousse de caméra d'un petit coup (0 à 1).</summary>
    [Export(PropertyHint.Range, "0,1,0.01")]
    public float MinShake { get; set; } = 0.18f;

    /// <summary>Secousse de caméra d'un coup énorme (0 à 1).</summary>
    [Export(PropertyHint.Range, "0,1,0.01")]
    public float MaxShake { get; set; } = 0.75f;

    /// <summary>Part des PV de la cible qui donne l'effet maximal.</summary>
    [Export(PropertyHint.Range, "0.05,1,0.05")]
    public float FullImpactRatio { get; set; } = 0.4f;

    /// <summary>Vitesse de jeu des animations de combat (1 = normale).</summary>
    [Export(PropertyHint.Range, "0.5,3,0.05")]
    public float AnimationSpeed { get; set; } = 1.3f;

    /// <summary>Vitesse en mode « combat rapide » (touche V ou option), en plus de la précédente.</summary>
    [Export(PropertyHint.Range, "1,4,0.1")]
    public float FastSpeed { get; set; } = 2f;

    /// <summary>Part des dégâts encaissée après une parade réussie.</summary>
    [ExportGroup("Réactions (parade en temps réel)")]
    [Export(PropertyHint.Range, "0,1,0.05")]
    public float ParryDamageFactor { get; set; } = 0.5f;

    /// <summary>Dégâts de la riposte après une parade parfaite.</summary>
    [Export(PropertyHint.Range, "0,10")]
    public int PerfectCounterDamage { get; set; } = 2;

    /// <summary>Annonce visible avant que l'anneau ne bouge.</summary>
    [Export(PropertyHint.Range, "0.2,2,0.05,suffix:s")]
    public double DefenseHeraldTime { get; set; } = 0.6;

    /// <summary>Durée de l'anneau qui se resserre, pour le coup le plus vif.</summary>
    [Export(PropertyHint.Range, "0.3,2,0.05,suffix:s")]
    public double DefenseLeadTime { get; set; } = 0.6;

    /// <summary>Tolérance d'une parade réussie autour de l'impact.</summary>
    [Export(PropertyHint.Range, "0.02,0.5,0.01,suffix:s")]
    public double ParryWindow { get; set; } = 0.09;

    /// <summary>Tolérance d'une parade parfaite autour de l'impact.</summary>
    [Export(PropertyHint.Range, "0.01,0.2,0.002,suffix:s")]
    public double PerfectWindow { get; set; } = 0.028;

    /// <summary>Tolérance d'une esquive autour de l'impact.</summary>
    [Export(PropertyHint.Range, "0.01,0.3,0.005,suffix:s")]
    public double DodgeWindow { get; set; } = 0.05;

    /// <summary>Dégâts reçus après une esquive ratée.</summary>
    [Export(PropertyHint.Range, "1,3,0.05")]
    public float FailedDodgeFactor { get; set; } = 1.5f;

    /// <summary>Fenêtres de la parade en temps réel.</summary>
    public DefenseTuning ToDefenseTuning() => new()
    {
        HeraldTime = DefenseHeraldTime,
        LeadTime = DefenseLeadTime,
        ParryWindow = System.Math.Max(PerfectWindow, ParryWindow),
        PerfectWindow = PerfectWindow,
        DodgeWindow = DodgeWindow,
    };

    /// <summary>Réglages du ressenti d'un coup, avec l'intensité des tremblements choisie par le joueur.</summary>
    public Isekai.Simulation.Feel.ImpactTuning ToImpactTuning(float shakeScale) => new()
    {
        MinHitstop = MinHitstop,
        MaxHitstop = System.Math.Max(MinHitstop, MaxHitstop),
        MinTrauma = MinShake,
        MaxTrauma = System.Math.Max(MinShake, MaxShake),
        FullImpactRatio = FullImpactRatio,
        ShakeScale = shakeScale,
    };

    public CombatRules ToRules() => new()
    {
        HandSize = HandSize,
        PressShare = PressShare,
        PerfectPressShare = PerfectPressShare,
        Ferocity = Ferocity,
        Bite = Bite,
        SwapCost = SwapCost,
        MomentumDamage = MomentumDamage,
        CritMultiplier = CritMultiplier,
        SneakDamage = SneakDamage,
        FuryAfterRound = FuryAfterRound,
        FuryPerRound = FuryPerRound,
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
        PincerDamage = PincerDamage,
        ShockDamage = ShockDamage,
        ShockRatio = ShockRatio,
        ToppleCost = ToppleCost,
        ToppleReach = ToppleReach,
        FallDamage = FallDamage,
        FallRatio = FallRatio,
        FireDamage = FireDamage,
        FireRatio = FireRatio,
        FireRounds = FireRounds,
        IceRounds = IceRounds,
        WebRounds = WebRounds,
        WebSteps = WebSteps,
        SoakedDecisionPoints = SoakedDecisionPoints,
        PreparationSeconds = PreparationSeconds,
        TurnSeconds = TurnSeconds,
        MaxTurnSeconds = System.Math.Max(TurnSeconds, MaxTurnSeconds),
        ParryDamageFactor = ParryDamageFactor,
        PerfectCounterDamage = PerfectCounterDamage,
        FailedDodgeFactor = FailedDodgeFactor,
    };
}
