using Isekai.Simulation.Cards;

namespace Isekai.Simulation.Combat;

/// <summary>
/// Lance en arrêt (voir <see cref="BraceEffect"/>) : elle attend, jusqu'au prochain tour du porteur, le premier qui approche.
/// Un coup préparé (<see cref="LyingInWaitEffect"/>) attend de même, mais tant qu'il n'a pas servi.
/// </summary>
public sealed record Brace(int Amount, CardDefinition Card, CardUse? Use = null)
{
    /// <summary>Jusqu'où va la pointe, en cases.</summary>
    public int Reach { get; init; } = 2;

    /// <summary>Coup préparé : il attend d'un tour à l'autre, et répond aussi à qui frappe de tout près.</summary>
    public bool Lasts { get; init; }
}
