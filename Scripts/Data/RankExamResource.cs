using Godot;
using Isekai.Simulation.Town;

namespace Isekai.Data;

/// <summary>L'épreuve qui ouvre un rang d'aventurier (données, dans <c>Data/catalog.tres</c>).</summary>
[GlobalClass]
public partial class RankExamResource : Resource
{
    /// <summary>Rang obtenu en la réussissant.</summary>
    [Export]
    public AdventurerRank Rank { get; set; } = AdventurerRank.E;

    [Export]
    public ExamKind Kind { get; set; }

    [Export]
    public string Title { get; set; } = string.Empty;

    /// <summary>Ce qu'on explique au comptoir.</summary>
    [Export(PropertyHint.MultilineText)]
    public string Brief { get; set; } = string.Empty;

    [Export(PropertyHint.MultilineText)]
    public string Won { get; set; } = string.Empty;

    [Export(PropertyHint.MultilineText)]
    public string Lost { get; set; } = string.Empty;

    /// <summary>Espèce à chasser, ou donjon à vider.</summary>
    [Export]
    public string TargetId { get; set; } = string.Empty;

    [ExportGroup("Duel")]
    [Export]
    public MonsterResource? Examiner { get; set; }

    /// <summary>Ses coups portent plus que ses cartes ne le disent, en pour cent : c'est son métier.</summary>
    [Export(PropertyHint.Range, "0,300")]
    public int ExaminerMastery { get; set; }

    /// <summary>Niveau minimum de l'examinateur ; il se met sinon à celui du héros.</summary>
    [Export(PropertyHint.Range, "1,40")]
    public int ExaminerLevel { get; set; } = 1;
}
