using System;
using System.Collections.Generic;
using System.Linq;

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

    /// <summary>
    /// Dernier niveau « d'apprentissage ». Au-delà, l'équipement ne progresse presque plus alors que les bêtes, elles,
    /// doublent de taille : c'est l'expérience du héros qui prend le relais (mesuré par « --balance=ladder »).
    /// </summary>
    public int SeasonedLevel { get; init; } = int.MaxValue;

    /// <summary>PV maximum gagnés à chaque niveau au-delà de <see cref="SeasonedLevel"/>.</summary>
    public int SeasonedHpPerLevel { get; init; } = 3;

    /// <summary>
    /// Dégâts gagnés à chaque niveau au-delà de <see cref="SeasonedLevel"/>, en pour cent de la carte jouée. Un bonus
    /// fixe ferait la part trop belle aux petites cartes, qu'on joue trois fois quand on n'en joue qu'une grosse.
    /// </summary>
    public int MasteryPerLevel { get; init; }

    /// <summary>XP en plus par niveau du monstre au-dessus du héros (0,25 = +25 % par niveau).</summary>
    public float XpPerLevelGap { get; init; } = 0.25f;

    /// <summary>
    /// Part d'XP d'un monstre plus faible : un niveau en dessous, deux, trois… ; la dernière vaut pour tout ce qui est
    /// plus loin. Une bête du même coin reste rentable, une bête du début ne l'est plus.
    /// </summary>
    public IReadOnlyList<float> XpBelow { get; init; } = new[] { 0.8f, 0.55f, 0.35f, 0.2f, 0.1f, 0.05f };

    /// <summary>Multiplicateur maximal : la prise de risque est récompensée, avec un plafond.</summary>
    public float MaxXpMultiplier { get; init; } = 2f;

    /// <summary>Multiplicateur d'XP selon l'écart de niveau (§7.2, §7.9).</summary>
    public float XpMultiplier(int heroLevel, int monsterLevel)
        => monsterLevel < heroLevel
            ? XpBelow[Math.Min(heroLevel - monsterLevel, XpBelow.Count) - 1]
            : Math.Min(1f + ((monsterLevel - heroLevel) * XpPerLevelGap), MaxXpMultiplier);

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
    public int BonusDecisionPoints(int characterLevel) => Reached(DecisionPointLevels, characterLevel);

    /// <summary>Dégâts gagnés grâce au niveau du personnage, en pour cent.</summary>
    public int Mastery(int characterLevel) => Math.Max(0, characterLevel - SeasonedLevel) * MasteryPerLevel;

    /// <summary>PV maximum gagnés depuis le niveau 1.</summary>
    public int BonusHp(int characterLevel)
    {
        int seasoned = Math.Max(0, characterLevel - SeasonedLevel);
        return ((characterLevel - 1 - seasoned) * HpPerLevel) + (seasoned * SeasonedHpPerLevel);
    }

    private static int Reached(IReadOnlyList<int> milestones, int characterLevel) => milestones.Count(level => characterLevel >= level);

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
