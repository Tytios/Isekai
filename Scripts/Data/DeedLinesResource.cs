using Godot;
using Isekai.Simulation.Town;

namespace Isekai.Data;

/// <summary>Ce que les gens disent d'un fait d'armes (ou d'une déconvenue) du héros.</summary>
[GlobalClass]
public partial class DeedLinesResource : Resource
{
    [Export]
    public DeedKind Kind { get; set; }

    /// <summary>Répliques. {sujet} : le monstre, la quête, le lieu ; {quand} : « hier », « il y a 3 jours ».</summary>
    [Export]
    public string[] Lines { get; set; } = System.Array.Empty<string>();
}
