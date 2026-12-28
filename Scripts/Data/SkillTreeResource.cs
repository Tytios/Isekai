using System.Linq;
using Godot;
using Isekai.Simulation.Progression;

namespace Isekai.Data;

/// <summary>L'arbre de compétences : ses branches et ses compétences.</summary>
[GlobalClass]
public partial class SkillTreeResource : Resource
{
    [Export]
    public Godot.Collections.Array<SkillBranchResource> Branches { get; set; } = new();

    [Export]
    public Godot.Collections.Array<SkillNodeResource> Nodes { get; set; } = new();

    /// <summary>Un pouvoir tous les cinq niveaux, à choisir parmi trois.</summary>
    [Export]
    public Godot.Collections.Array<PowerResource> Powers { get; set; } = new();

    public SkillTree ToTree() => new(Nodes.Select(n => n.ToNode()));
}
