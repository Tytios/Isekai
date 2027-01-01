using System.Linq;
using Godot;
using Isekai.Simulation.Town;

namespace Isekai.Data;

/// <summary>
/// Un habitant du village (§11) : apparence, emploi du temps et répliques écrites à la main.
/// Éditable dans <c>Data/Villagers/*.tres</c>.
/// </summary>
[GlobalClass]
public partial class VillagerResource : Resource
{
    [Export]
    public string Id { get; set; } = string.Empty;

    [Export]
    public string Name { get; set; } = string.Empty;

    /// <summary>Son rôle au village (« Aubergiste »).</summary>
    [Export]
    public string Role { get; set; } = string.Empty;

    [Export]
    public UnitVisualResource? Visual { get; set; }

    /// <summary>Celui ou celle qui prendra sa place et son nom, si une mort du héros l'efface (vide : ne s'efface pas).</summary>
    [Export]
    public PackedScene? Other { get; set; }

    /// <summary>Ce dont il se souvient, une fois tel lieu relevé (voir <see cref="DialogueLineResource.AfterWork"/>).</summary>
    [Export]
    public Godot.Collections.Array<DialogueLineResource> Memories { get; set; } = new();

    /// <summary>Service rendu par l'habitant : texte du choix dans la conversation (vide : aucun).</summary>
    [Export]
    public string ServiceLabel { get; set; } = string.Empty;

    /// <summary>Onglet du village que ce service ouvre (0 guilde, 1 marchand, 2 auberge…).</summary>
    [Export(PropertyHint.Range, "0,5")]
    public int ServiceTab { get; set; }

    /// <summary>
    /// Ce dont il fait commerce (identifiants d'objets, « w:… » pour une arme). Personne d'autre dans le village n'en
    /// vend, sauf un autre qui l'a aussi dans sa liste.
    /// </summary>
    [ExportGroup("Commerce et métier")]
    [Export]
    public string[] Wares { get; set; } = System.Array.Empty<string>();

    /// <summary>Il tient le bazar : il rachète tout et vend ce que les autres ne vendent pas.</summary>
    [Export]
    public bool SellsEverythingElse { get; set; }

    /// <summary>Ce qu'on trouve chez lui, en quelques mots.</summary>
    [Export]
    public string TradeHint { get; set; } = string.Empty;

    /// <summary>Lieux de son emploi du temps où il travaille (vide : partout, sauf chez lui).</summary>
    [Export]
    public string[] WorkingPlaces { get; set; } = System.Array.Empty<string>();

    /// <summary>Métiers dont il est maître.</summary>
    [Export]
    public Godot.Collections.Array<Profession> Teaches { get; set; } = new();

    /// <summary>Jusqu'où il sait réparer armes et tenues : 1, comme neuf ; 0, il ne répare rien.</summary>
    [Export(PropertyHint.Range, "0,1,0.05")]
    public float Mends { get; set; }

    /// <summary>Ce qu'il dit en regardant l'équipement.</summary>
    [Export(PropertyHint.MultilineText)]
    public string MendsLine { get; set; } = string.Empty;

    /// <summary>Il enseigne la magie, à qui en a déjà.</summary>
    [Export]
    public bool TeachesMagic { get; set; }

    /// <summary>
    /// Sa place dans la salle où il passe sa journée, taverne ou hall de la guilde (nœud de <c>Places</c>) ; vide : avec les clients, près de
    /// l'âtre. Au poste « desk » se tient la réceptionniste, qui conseille et reçoit les quêtes.
    /// </summary>
    [ExportGroup("Vie quotidienne")]
    [Export]
    public string Post { get; set; } = string.Empty;

    /// <summary>Objet qu'il porte toujours contre lui (plateau, luth) ; aucun par défaut.</summary>
    [Export]
    public PackedScene? Carried { get; set; }

    /// <summary>Place de cet objet sur le modèle au repos.</summary>
    [Export]
    public Transform3D CarriedAt { get; set; } = Transform3D.Identity;

    /// <summary>Sa maison : un lieu du village (nœud de <c>Places</c>) devant sa porte ; vide : l'une des maisons du hameau.</summary>
    [Export]
    public string Home { get; set; } = string.Empty;

    /// <summary>Chez lui, il y a toujours une assiette de soupe pour le héros.</summary>
    [Export]
    public bool ServesSoup { get; set; }

    /// <summary>De la famille du héros : prend la couleur de peau choisie à la création.</summary>
    [Export]
    public bool IsKin { get; set; }

    [Export]
    public Godot.Collections.Array<ScheduleEntryResource> Schedule { get; set; } = new();

    [Export]
    public Godot.Collections.Array<DialogueLineResource> Lines { get; set; } = new();

    /// <summary>Il ne s'installe qu'une fois ce chantier du village fini (vide : il est d'ici).</summary>
    [Export]
    public string NeedsWork { get; set; } = string.Empty;

    public bool IsTrader => SellsEverythingElse || Wares.Length > 0;

    /// <summary>Où il travaille.</summary>
    public string[] WorkPlaces() => WorkingPlaces.Length > 0 ? WorkingPlaces : Schedule.Select(e => e.Place).Where(p => !Routine.IsHome(p)).Distinct().ToArray();

    public bool WorksAt(string? place) => place is not null && WorkPlaces().Contains(place);

    public Trader ToTrader() => new(Id, Wares, SellsEverythingElse, WorkPlaces());

    public ScheduleEntry[] ToSchedule() => Schedule.Select(e => e.ToEntry()).ToArray();

    public DialogueLine[] ToLines() => Lines.Select(l => l.ToLine()).ToArray();
}
