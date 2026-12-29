using System;

namespace Isekai.Simulation.Combat;

/// <summary>
/// Constantes d'équilibrage du combat. Les valeurs par défaut sont celles des notes de
/// conception ; en jeu, elles sont lues depuis <c>Data/combat_rules.tres</c>.
/// </summary>
public sealed record CombatRules
{
    /// <summary>Dégâts d'un coup critique, par rapport à un coup normal.</summary>
    public float CritMultiplier { get; init; } = 1.5f;

    /// <summary>Dégâts gagnés pendant le premier tour par celui qui a frappé sans être vu (0,2 = 20 %).</summary>
    public float SneakDamage { get; init; } = 0.2f;

    /// <summary>
    /// Acharnement : passé ce tour, chaque attaque gagne <see cref="FuryPerRound"/> dégâts de plus par tour. Sans cela, deux
    /// combattants qui parent plus qu'ils ne frappent ne finiraient jamais.
    /// </summary>
    public int FuryAfterRound { get; init; } = 8;

    /// <summary>Dégâts gagnés à chaque tour d'acharnement.</summary>
    public int FuryPerRound { get; init; } = 2;

    /// <summary>PD que coûte un changement d'arme, une fois par tour.</summary>
    public int SwapCost { get; init; } = 2;

    /// <summary>Part des PV max rendue à un héros qui a fait place nette avant la vague suivante.</summary>
    public float WaveRelief { get; init; } = 0.12f;

    /// <summary>Dégâts en plus pour la première attaque qui suit un changement d'arme, dans le même tour.</summary>
    public int MomentumDamage { get; init; } = 2;

    /// <summary>Coup appuyé (§7.11 bis) : part des dégâts de la carte frappée en plus, réussi puis parfait.</summary>
    public float PressShare { get; init; } = 0.3f;

    public float PerfectPressShare { get; init; } = 0.6f;

    /// <summary>Taille de la main (§7.1).</summary>
    public int HandSize { get; init; } = 6;

    /// <summary>Ce que les bêtes frappent en plus, en pour cent de leurs cartes : des combats courts, où chaque coup compte (§7.1 ter).</summary>
    public int Ferocity { get; init; }

    /// <summary>Dégâts en plus à chaque coup de bête, toujours les mêmes : ils pèsent au début, puis se perdent dans la masse.</summary>
    public int Bite { get; init; }

    /// <summary>Effet du moral par niveau d'écart (0,05 = 5 % par niveau).</summary>
    public float MoralePerLevel { get; init; } = 0.05f;

    /// <summary>Plafond du moral, en positif comme en négatif (§7.9 : environ ±30 %).</summary>
    public float MoraleCap { get; init; } = 0.3f;

    /// <summary>Moral perdu par chaque allié quand un combattant tombe (§7.9 : moral dynamique).</summary>
    public float AllyFallenMorale { get; init; } = 0.1f;

    /// <summary>Moral perdu par la meute quand son chef tombe.</summary>
    public float LeaderFallenMorale { get; init; } = 0.3f;

    /// <summary>Moral gagné par le camp qui abat un adversaire.</summary>
    public float KillMorale { get; init; } = 0.05f;

    /// <summary>Sous cette fraction de PV, le combattant perd du moral (une seule fois).</summary>
    public float LowHealthRatio { get; init; } = 0.3f;

    /// <summary>Moral perdu quand les PV passent sous <see cref="LowHealthRatio"/>.</summary>
    public float LowHealthMorale { get; init; } = 0.1f;

    /// <summary>À ce moral ou en dessous, un monstre capable de fuir cherche à le faire (moral effondré).</summary>
    public float MoraleBreakThreshold { get; init; } = -0.25f;

    /// <summary>Cases de portée en plus (ou en moins) par niveau de hauteur, pour les attaques à distance (§7.5).</summary>
    public int HeightRangeBonus { get; init; } = 1;

    /// <summary>Dégâts en plus par niveau de surplomb (§7.5).</summary>
    public int HeightDamageBonus { get; init; } = 1;

    /// <summary>
    /// Prise en tenaille (§7.5 bis) : dégâts en plus au contact quand la cible est coincée entre l'attaquant et l'un des
    /// siens, ou contre un arbre, un rocher, un mur.
    /// </summary>
    public int PincerDamage { get; init; } = 2;

    // Dégâts du décor (§7.14) : un minimum, ou une part des PV max si elle est plus grande.

    /// <summary>Choc contre un obstacle ou un autre combattant.</summary>
    public int ShockDamage { get; init; } = 3;

    public float ShockRatio { get; init; } = 0.08f;

    /// <summary>PD pour renverser un rocher voisin.</summary>
    public int ToppleCost { get; init; } = 3;

    /// <summary>Cases qu'il parcourt au plus.</summary>
    public int ToppleReach { get; init; } = 3;

    /// <summary>Chute, par niveau de butte.</summary>
    public int FallDamage { get; init; } = 3;

    public float FallRatio { get; init; } = 0.08f;

    /// <summary>Case en feu : en y entrant, et en y commençant son tour.</summary>
    public int FireDamage { get; init; } = 2;

    public float FireRatio { get; init; } = 0.05f;

    /// <summary>Tours de table pendant lesquels une case brûle.</summary>
    public int FireRounds { get; init; } = 2;

    /// <summary>Tours de table avant que la glace fonde.</summary>
    public int IceRounds { get; init; } = 3;

    /// <summary>Tours de table avant qu'une toile au sol se défasse.</summary>
    public int WebRounds { get; init; } = 4;

    /// <summary>Pas que coûte l'entrée dans une toile.</summary>
    public int WebSteps { get; init; } = 3;

    /// <summary>PD perdus au tour suivant par celui qu'on pousse à l'eau.</summary>
    public int SoakedDecisionPoints { get; init; } = 2;

    /// <summary>Durée de la phase de préparation (choix de la case de départ), en secondes.</summary>
    public double PreparationSeconds { get; init; } = 30;

    /// <summary>Temps apporté par chaque tour du joueur (sablier), en secondes.</summary>
    public double TurnSeconds { get; init; } = 30;

    /// <summary>Temps maximal d'un tour, report des secondes non utilisées compris.</summary>
    public double MaxTurnSeconds { get; init; } = 60;

    /// <summary>Part des dégâts encaissée après une parade réussie (§7.11 : 0,5 = moitié).</summary>
    public float ParryDamageFactor { get; init; } = 0.5f;

    /// <summary>Dégâts reçus après une esquive ratée (1,5 = moitié en plus).</summary>
    public float FailedDodgeFactor { get; init; } = 1.5f;

    /// <summary>Dégâts de la contre-attaque après une parade parfaite.</summary>
    public int PerfectCounterDamage { get; init; } = 2;

    /// <summary>
    /// Modificateur de moral d'un combattant de niveau <paramref name="ownLevel"/> face à un
    /// adversaire de niveau <paramref name="opponentLevel"/>, plafonné.
    /// </summary>
    public float Morale(int ownLevel, int opponentLevel)
        => Math.Clamp((ownLevel - opponentLevel) * MoralePerLevel, -MoraleCap, MoraleCap);
}
