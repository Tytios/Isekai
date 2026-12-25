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

    /// <summary>Service rendu par l'habitant : texte du choix dans la conversation (vide : aucun).</summary>
    [Export]
    public string ServiceLabel { get; set; } = string.Empty;

    /// <summary>Onglet du village que ce service ouvre (0 guilde, 1 marchand, 2 auberge…).</summary>
    [Export(PropertyHint.Range, "0,4")]
    public int ServiceTab { get; set; }

    /// <summary>
    /// Sa place dans la salle où il passe sa journée, taverne ou hall de la guilde (nœud de <c>Places</c>) ; vide : avec les clients, près de
    /// l'âtre. Au poste « desk » se tient la réceptionniste, qui valide et reçoit les quêtes.
    /// </summary>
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

    public ScheduleEntry[] ToSchedule() => Schedule.Select(e => e.ToEntry()).ToArray();

    public DialogueLine[] ToLines() => Lines.Select(l => l.ToLine()).ToArray();
}
