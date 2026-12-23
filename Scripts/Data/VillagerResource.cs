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

    [Export]
    public Godot.Collections.Array<ScheduleEntryResource> Schedule { get; set; } = new();

    [Export]
    public Godot.Collections.Array<DialogueLineResource> Lines { get; set; } = new();

    public ScheduleEntry[] ToSchedule() => Schedule.Select(e => e.ToEntry()).ToArray();

    public DialogueLine[] ToLines() => Lines.Select(l => l.ToLine()).ToArray();
}
