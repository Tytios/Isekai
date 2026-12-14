using System;
using System.Collections.Generic;

namespace Isekai.Simulation.Progression;

/// <summary>
/// Constantes de progression : XP des cartes et du personnage, paliers, emplacements de deck
/// (notes de conception §6 et §7.2). En jeu, lues depuis <c>Data/progression_rules.tres</c>.
/// </summary>
/// <remarks>
/// Les seuils sont <b>cumulés</b> : <c>CardLevelThresholds = [20, 60]</c> signifie niveau 2
/// à 20 XP au total, niveau 3 à 60 XP. Le nombre de seuils fixe donc le niveau maximal.
/// </remarks>
public sealed record ProgressionRules
{
    /// <summary>XP de carte gagnée à chaque utilisation, contre un adversaire de même niveau.</summary>
    public int CardXpPerUse { get; init; } = 10;

    /// <summary>XP de carte en plus pour le coup de grâce.</summary>
    public int FinishingBlowXp { get; init; } = 10;

    /// <summary>XP cumulée nécessaire pour chaque niveau de carte à partir du niveau 2.</summary>
    public IReadOnlyList<int> CardLevelThresholds { get; init; } = new[] { 20, 50, 100, 170 };

    /// <summary>XP de personnage par niveau du monstre vaincu.</summary>
    public int CharacterXpPerMonsterLevel { get; init; } = 15;

    /// <summary>XP cumulée nécessaire pour chaque niveau de personnage à partir du niveau 2.</summary>
    public IReadOnlyList<int> CharacterLevelThresholds { get; init; } = new[] { 30, 80, 150, 250, 400 };

    /// <summary>Emplacements de deck au départ (§7.1 : 3).</summary>
    public int StartingDeckSlots { get; init; } = 3;

    /// <summary>Niveaux de personnage qui ajoutent chacun un emplacement de deck.</summary>
    public IReadOnlyList<int> DeckSlotLevels { get; init; } = new[] { 3, 5, 8 };

    /// <summary>Niveaux de personnage qui ajoutent chacun 1 PD par tour (§6 : paliers de PD).</summary>
    public IReadOnlyList<int> DecisionPointLevels { get; init; } = new[] { 4, 7, 10 };

    /// <summary>Taille maximale du deck (§7.1 : 20).</summary>
    public int MaxDeckSize { get; init; } = 20;

    /// <summary>PV maximum gagnés à chaque niveau de personnage.</summary>
    public int HpPerLevel { get; init; } = 3;

    /// <summary>Variation de l'XP par niveau d'écart avec le monstre (0,25 = ±25 % par niveau).</summary>
    public float XpPerLevelGap { get; init; } = 0.25f;

    /// <summary>Multiplicateur minimal : un monstre bien plus faible ne rapporte presque rien.</summary>
    public float MinXpMultiplier { get; init; } = 0.1f;

    /// <summary>Multiplicateur maximal : la prise de risque est récompensée, avec un plafond.</summary>
    public float MaxXpMultiplier { get; init; } = 2f;

    /// <summary>Multiplicateur d'XP selon l'écart de niveau (§7.2, §7.9).</summary>
    public float XpMultiplier(int heroLevel, int monsterLevel)
        => Math.Clamp(1f + (monsterLevel - heroLevel) * XpPerLevelGap, MinXpMultiplier, MaxXpMultiplier);

    /// <summary>Niveau atteint avec <paramref name="xp"/> XP cumulée, d'après des seuils.</summary>
    public static int LevelFor(int xp, IReadOnlyList<int> thresholds)
    {
        int level = 1;
        foreach (int threshold in thresholds)
        {
            if (xp < threshold)
            {
                break;
            }

            level++;
        }

        return level;
    }

    /// <summary>XP cumulée qu'il faut pour passer au niveau suivant, ou <c>null</c> au niveau maximal.</summary>
    public static int? NextThreshold(int level, IReadOnlyList<int> thresholds)
        => level - 1 < thresholds.Count ? thresholds[level - 1] : null;

    /// <summary>PD gagnés par tour grâce aux paliers de niveau du personnage.</summary>
    public int BonusDecisionPoints(int characterLevel)
    {
        int bonus = 0;
        foreach (int level in DecisionPointLevels)
        {
            if (characterLevel >= level)
            {
                bonus++;
            }
        }

        return bonus;
    }

    /// <summary>Nombre d'emplacements de deck au niveau de personnage donné.</summary>
    public int DeckSlots(int characterLevel)
    {
        int slots = StartingDeckSlots;
        foreach (int level in DeckSlotLevels)
        {
            if (characterLevel >= level)
            {
                slots++;
            }
        }

        return Math.Min(slots, MaxDeckSize);
    }
}
