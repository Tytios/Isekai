using System.Linq;
using Godot;
using Isekai.Simulation.Progression;

namespace Isekai.Data;

/// <summary>Réglages de progression : XP des cartes et du personnage (<c>Data/progression_rules.tres</c>).</summary>
[GlobalClass]
public partial class ProgressionRulesResource : Resource
{
    [ExportGroup("Cartes")]
    [Export(PropertyHint.Range, "1,100")]
    public int CardXpPerUse { get; set; } = 10;

    [Export(PropertyHint.Range, "0,100")]
    public int FinishingBlowXp { get; set; } = 10;

    /// <summary>XP cumulée pour chaque niveau de carte à partir du niveau 2.</summary>
    [Export]
    public int[] CardLevelThresholds { get; set; } = { 20, 50, 100, 170 };

    [ExportGroup("Personnage")]
    [Export(PropertyHint.Range, "1,100")]
    public int CharacterXpPerMonsterLevel { get; set; } = 15;

    /// <summary>XP cumulée pour chaque niveau de personnage à partir du niveau 2.</summary>
    [Export]
    public int[] CharacterLevelThresholds { get; set; } = { 30, 80, 150, 250, 400, 600, 850, 1150, 1500 };

    [Export(PropertyHint.Range, "1,20")]
    public int StartingDeckSlots { get; set; } = 3;

    /// <summary>Niveaux de personnage qui ajoutent chacun un emplacement de deck.</summary>
    [Export]
    public int[] DeckSlotLevels { get; set; } = { 3, 5, 8, 10 };

    /// <summary>Niveaux de personnage qui ajoutent chacun 1 PD par tour.</summary>
    [Export]
    public int[] DecisionPointLevels { get; set; } = { 4, 7, 10 };

    [Export(PropertyHint.Range, "0,20")]
    public int HpPerLevel { get; set; } = 3;

    /// <summary>Au-delà de ce niveau, chaque niveau donne <see cref="SeasonedHpPerLevel"/> PV.</summary>
    [Export(PropertyHint.Range, "1,100")]
    public int SeasonedLevel { get; set; } = 100;

    [Export(PropertyHint.Range, "0,30")]
    public int SeasonedHpPerLevel { get; set; } = 3;

    /// <summary>Dégâts en plus par niveau au-delà de <see cref="SeasonedLevel"/>, en pour cent de la carte.</summary>
    [Export(PropertyHint.Range, "0,20")]
    public int MasteryPerLevel { get; set; }

    [ExportGroup("Écart de niveau")]
    [Export(PropertyHint.Range, "0,1,0.05")]
    public float XpPerLevelGap { get; set; } = 0.25f;

    /// <summary>Part d'XP d'un monstre plus faible de 1, 2, 3… niveaux ; la dernière vaut au-delà.</summary>
    [Export]
    public float[] XpBelow { get; set; } = { 0.8f, 0.55f, 0.35f, 0.2f, 0.1f, 0.05f };

    [Export(PropertyHint.Range, "1,5,0.1")]
    public float MaxXpMultiplier { get; set; } = 2f;

    public ProgressionRules ToRules() => new()
    {
        CardXpPerUse = CardXpPerUse,
        FinishingBlowXp = FinishingBlowXp,
        CardLevelThresholds = CardLevelThresholds.ToArray(),
        CharacterXpPerMonsterLevel = CharacterXpPerMonsterLevel,
        CharacterLevelThresholds = CharacterLevelThresholds.ToArray(),
        StartingDeckSlots = StartingDeckSlots,
        DeckSlotLevels = DeckSlotLevels.ToArray(),
        DecisionPointLevels = DecisionPointLevels.ToArray(),
        HpPerLevel = HpPerLevel,
        SeasonedLevel = SeasonedLevel,
        SeasonedHpPerLevel = SeasonedHpPerLevel,
        MasteryPerLevel = MasteryPerLevel,
        XpPerLevelGap = XpPerLevelGap,
        XpBelow = XpBelow.ToArray(),
        MaxXpMultiplier = MaxXpMultiplier,
    };
}
