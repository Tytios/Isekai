using Isekai.Simulation.Cards;

namespace Isekai.Simulation.Combat;

/// <summary>
/// Lance en arrêt (voir <see cref="BraceEffect"/>) : elle attend, jusqu'au prochain tour du porteur, le premier qui approche.
/// </summary>
public sealed record Brace(int Amount, CardDefinition Card, CardUse? Use = null)
{
    /// <summary>Jusqu'où va la pointe, en cases.</summary>
    public const int Reach = 2;
}
