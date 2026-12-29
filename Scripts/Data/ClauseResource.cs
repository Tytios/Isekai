using Godot;
using Isekai.Simulation.Town;

namespace Isekai.Data;

/// <summary>Une clause d'annonce (§10.5 ter), dans <c>Data/Clauses/*.tres</c> : ce qu'elle demande, et la mauvaise raison qui va avec.</summary>
[GlobalClass]
public partial class ClauseResource : Resource
{
    [Export]
    public string Id { get; set; } = string.Empty;

    [Export]
    public ClauseKind Kind { get; set; }

    /// <summary>Nombre de tours, pour qui en compte.</summary>
    [Export(PropertyHint.Range, "0,20")]
    public int Amount { get; set; }

    /// <summary>Part de la prime en plus.</summary>
    [Export(PropertyHint.Range, "0,2,0.05")]
    public float Share { get; set; } = 0.5f;

    /// <summary>La condition en trois mots, pour l'écran.</summary>
    [Export]
    public string Short { get; set; } = string.Empty;

    /// <summary>Ce que l'auteur griffonne au bas du papier : la condition, et pourquoi.</summary>
    [Export(PropertyHint.MultilineText)]
    public string[] Notes { get; set; } = System.Array.Empty<string>();

    public ClauseDefinition ToDefinition() => new(Id, Kind, Amount, Share);
}
