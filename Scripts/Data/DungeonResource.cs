using Godot;
using Isekai.Simulation.Living;

namespace Isekai.Data;

/// <summary>Un donjon du monde : où il s'ouvre, qui l'a bâti, qui l'occupe (voir <see cref="Dungeons"/>).</summary>
[GlobalClass]
public partial class DungeonResource : Resource
{
    [Export]
    public string Id { get; set; } = string.Empty;

    [Export]
    public string Name { get; set; } = string.Empty;

    /// <summary>Distance du départ, en dalles.</summary>
    [Export(PropertyHint.Range, "3,40")]
    public int Distance { get; set; } = 6;

    /// <summary>Niveau de ceux qui l'occupent.</summary>
    [Export(PropertyHint.Range, "1,50")]
    public int Level { get; set; } = 3;

    [Export(PropertyHint.Range, "3,6")]
    public int Rooms { get; set; } = 4;

    /// <summary>Occupants d'une salle ordinaire.</summary>
    [Export(PropertyHint.Range, "1,5")]
    public int Crowd { get; set; } = 2;

    [Export]
    public DenStyle Style { get; set; } = DenStyle.Camp;

    /// <summary>Ceux qu'on y croise.</summary>
    [Export]
    public Godot.Collections.Array<MonsterResource> Dwellers { get; set; } = new();

    /// <summary>Le maître des lieux, dans la dernière salle.</summary>
    [Export]
    public MonsterResource? Master { get; set; }

    /// <summary>Son titre.</summary>
    [Export]
    public string MasterName { get; set; } = string.Empty;

    /// <summary>Ce qu'on voit depuis le seuil.</summary>
    [ExportGroup("Récit")]
    [Export(PropertyHint.MultilineText)]
    public string Threshold { get; set; } = string.Empty;

    /// <summary>Ce qu'on en raconte à la taverne. {lieu} : la direction.</summary>
    [Export(PropertyHint.MultilineText)]
    public string Hearsay { get; set; } = string.Empty;

    /// <summary>Ce qu'on comprend du lieu, une fois au fond.</summary>
    [Export(PropertyHint.MultilineText)]
    public string Story { get; set; } = string.Empty;
}
