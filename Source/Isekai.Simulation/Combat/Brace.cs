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

    /// <summary>De combien de cases il repousse celui qu'il touche.</summary>
    public int Push { get; init; }

    /// <summary>PD qu'y laisse celui qu'il touche.</summary>
    public int Daze { get; init; }
}

/// <summary>Ce qu'une garde rend à qui s'y casse les dents (voir <see cref="RiposteEffect"/>), jusqu'au prochain tour du porteur.</summary>
/// <param name="Damage">Dégâts rendus.</param>
/// <param name="Push">Cases dont l'attaquant est repoussé.</param>
/// <param name="Reach">Jusqu'où elle porte.</param>
public sealed record Riposte(int Damage, int Push, int Reach);
