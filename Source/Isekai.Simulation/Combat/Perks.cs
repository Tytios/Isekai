using Isekai.Simulation.Progression;

namespace Isekai.Simulation.Combat;

/// <summary>
/// Ce que l'arbre de compétences change dans un combat, pour un combattant (notes de conception §6.2). Tout vaut zéro
/// chez les monstres et chez qui n'a rien appris.
/// </summary>
public sealed record Perks
{
    /// <summary>Les pouvoirs choisis (§6.2 bis).</summary>
    public HeroPower Powers { get; init; }

    public bool Has(HeroPower power) => (Powers & power) != 0;

    public static readonly Perks None = new();

    /// <summary>PD en moins pour sortir l'arme de son dos.</summary>
    public int SwapDiscount { get; init; }

    /// <summary>Dégâts ajoutés à l'élan d'un changement d'arme.</summary>
    public int Momentum { get; init; }

    /// <summary>Dégâts ajoutés à ses cartes au premier tour.</summary>
    public int Opening { get; init; }

    /// <summary>PD rendus quand un ennemi tombe sous ses coups, une fois par tour.</summary>
    public int KillPoints { get; init; }

    /// <summary>Dégâts ajoutés à ses cartes quand il est au plus mal.</summary>
    public int LastStand { get; init; }

    /// <summary>Dégâts ajoutés au coup offert par un enchaînement réussi.</summary>
    public int Combo { get; init; }

    /// <summary>Parade ajoutée à chaque carte qui en donne.</summary>
    public int Block { get; init; }

    /// <summary>Parade déjà en place quand le combat commence.</summary>
    public int Guard { get; init; }

    /// <summary>Dégâts ajoutés à la riposte d'une parade parfaite.</summary>
    public int Counter { get; init; }

    /// <summary>Cartes de statut écartées à chaque combat.</summary>
    public int StatusWard { get; init; }

    /// <summary>Coups mortels auxquels il survit à chaque combat, avec un seul PV.</summary>
    public int Survive { get; init; }

    /// <summary>Pas ajoutés à chaque tour.</summary>
    public int FreeSteps { get; init; }

    /// <summary>Dégâts ajoutés à ses cartes quand il frappe de plus haut.</summary>
    public int Heights { get; init; }

    /// <summary>Soin ajouté à ce qu'il prend à sa ceinture, en pour cent.</summary>
    public int Remedies { get; init; }

    // Ce que seules des pièces rares apportent (§7.19) : une façon de jouer, plus qu'un chiffre.

    /// <summary>Pas à faire dans le tour pour que <see cref="Stride"/> compte.</summary>
    public const int StrideSteps = 3;

    /// <summary>PD gardés au plus que <see cref="Spare"/> change en parade.</summary>
    public const int SpareLimit = 3;

    /// <summary>Dégâts ajoutés à ses cartes une fois qu'il a assez marché dans le tour.</summary>
    public int Stride { get; init; }

    /// <summary>PD en moins sur la première attaque après un changement d'arme.</summary>
    public int Ease { get; init; }

    /// <summary>Parade gagnée en fin de tour pour chaque PD qu'il n'a pas dépensé.</summary>
    public int Spare { get; init; }

    /// <summary>Dégâts ajoutés à ses cartes pour chaque carte de statut dans sa main.</summary>
    public int Grudge { get; init; }

    /// <summary>PV que perd celui qui le blesse au corps à corps.</summary>
    public int Thorns { get; init; }

    /// <summary>Dégâts ajoutés à sa première attaque après un tour passé sans attaquer.</summary>
    public int Patience { get; init; }

    /// <summary>PV perdus au début de chaque tour, contre un PD de plus.</summary>
    public int Pact { get; init; }

    /// <summary>Pas offerts quand un ennemi tombe sous ses coups.</summary>
    public int Chase { get; init; }

    /// <summary>On ne le repousse plus, et un tour fini là où il a commencé lui rend tant de PV.</summary>
    public int Rooted { get; init; }

    /// <summary>Aucun coup ne lui retire plus que cette part de sa vie, en pour cent (0 : pas de limite).</summary>
    public int Shell { get; init; }

    /// <summary>Dégâts ajoutés au coup appuyé (§7.11 bis).</summary>
    public int Press { get; init; }

    /// <summary>Dégâts que sa première attaque de chaque tour envoie aux ennemis voisins de sa cible.</summary>
    public int Spark { get; init; }
}
