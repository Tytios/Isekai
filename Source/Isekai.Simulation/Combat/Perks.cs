namespace Isekai.Simulation.Combat;

/// <summary>
/// Ce que l'arbre de compétences change dans un combat, pour un combattant (notes de conception §6.2). Tout vaut zéro
/// chez les monstres et chez qui n'a rien appris.
/// </summary>
public sealed record Perks
{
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

    /// <summary>Pas offerts à chaque tour.</summary>
    public int FreeSteps { get; init; }

    /// <summary>Dégâts ajoutés à ses cartes quand il frappe de plus haut.</summary>
    public int Heights { get; init; }

    /// <summary>Soin ajouté à ce qu'il prend à sa ceinture, en pour cent.</summary>
    public int Remedies { get; init; }
}
