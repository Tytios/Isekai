namespace Isekai.Simulation.Combat;

/// <summary>
/// Personnalité d'un monstre en combat (notes de conception §9). Lue depuis les données.
/// </summary>
public sealed record AiProfile
{
    /// <summary>Sous cette fraction de PV, le monstre cherche à fuir (0 = ne fuit jamais).</summary>
    public float FleeHealthRatio { get; init; }

    /// <summary>Bonus de score des cartes de statut (le slime aime cracher).</summary>
    public int StatusPreference { get; init; }
}
