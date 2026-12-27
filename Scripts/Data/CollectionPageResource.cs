using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Simulation.Progression;
using Isekai.Simulation.World;

namespace Isekai.Data;

/// <summary>Ce qu'on collectionne.</summary>
public enum CollectionKind
{
    Beasts,
    Fish,
    Finds,
}

/// <summary>Une page du carnet de collection (<c>Data/Collection/</c>) et ce qu'elle vaut, une fois pleine.</summary>
[GlobalClass]
public partial class CollectionPageResource : Resource
{
    [Export]
    public string Id { get; set; } = string.Empty;

    [Export]
    public string Title { get; set; } = string.Empty;

    [Export]
    public CollectionKind Kind { get; set; }

    /// <summary>Poissons ou récoltes de la page (l'objet qu'on en tire).</summary>
    [Export]
    public string[] Entries { get; set; } = System.Array.Empty<string>();

    /// <summary>Page de bêtes : celles de cette région ; sinon, toutes celles d'un rang.</summary>
    [Export]
    public string Region { get; set; } = string.Empty;

    [Export]
    public MonsterRank Rank { get; set; }

    [ExportGroup("Récompense")]
    [Export]
    public int Copper { get; set; }

    [Export]
    public Godot.Collections.Dictionary<string, int> Gifts { get; set; } = new();

    /// <summary>Ce qu'en dit celle à qui on la montre.</summary>
    [Export(PropertyHint.MultilineText)]
    public string Words { get; set; } = string.Empty;

    public CollectionPage ToPage(IEnumerable<MonsterResource> species)
        => new(Id, Kind == CollectionKind.Beasts ? species.Where(Holds).Select(m => m.Id).ToList() : Entries);

    public bool Holds(MonsterResource species) => Kind == CollectionKind.Beasts && (Region.Length > 0 ? species.Region == Region : species.Region.Length == 0 && species.Rank == Rank);
}
