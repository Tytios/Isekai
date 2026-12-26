using System.Linq;
using Godot;
using Isekai.Simulation.Town;

namespace Isekai.Data;

/// <summary>Un chantier du village : ce qu'il coûte, ce qu'on en dit, et ce qu'on voit sur place à chaque étape.</summary>
[GlobalClass]
public partial class VillageWorkResource : Resource
{
    /// <summary>Identifiant stable (sauvegarde).</summary>
    [Export]
    public string Id { get; set; } = string.Empty;

    /// <summary>« La grande digue ».</summary>
    [Export]
    public string Name { get; set; } = string.Empty;

    /// <summary>Ce qu'en dit celui qui tient les comptes.</summary>
    [Export(PropertyHint.MultilineText)]
    public string Pitch { get; set; } = string.Empty;

    /// <summary>Ce qu'on voit sur place tant que rien n'est fait.</summary>
    [Export(PropertyHint.MultilineText)]
    public string Before { get; set; } = string.Empty;

    /// <summary>Ce qu'on voit pendant les travaux.</summary>
    [Export(PropertyHint.MultilineText)]
    public string During { get; set; } = string.Empty;

    /// <summary>Ce qu'en dit celui qui tient les comptes, une fois fini.</summary>
    [Export(PropertyHint.MultilineText)]
    public string Thanks { get; set; } = string.Empty;

    [ExportGroup("Coût")]
    [Export]
    public int Copper { get; set; }

    [Export]
    public Godot.Collections.Dictionary<string, int> Materials { get; set; } = new();

    [Export(PropertyHint.Range, "1,10")]
    public int Days { get; set; } = 2;

    /// <summary>Chantier à finir d'abord (vide : aucun).</summary>
    [Export]
    public string After { get; set; } = string.Empty;

    /// <summary>Points d'estime gagnés au village quand il est fini.</summary>
    [Export]
    public int Standing { get; set; } = 1;

    /// <summary>
    /// Décors, dans le repère du village (leurs modèles peuvent être des obstacles ; nœuds <c>Places</c>,
    /// <c>Interactions</c> et <c>Lamps</c> comme dans la scène du village).
    /// </summary>
    [ExportGroup("Sur place")]
    [Export]
    public PackedScene? OpenScene { get; set; }

    [Export]
    public PackedScene? BuildingScene { get; set; }

    [Export]
    public PackedScene? DoneScene { get; set; }

    /// <summary>Une fois fini, ce qu'on peut y prendre une fois par jour.</summary>
    [ExportGroup("Chaque jour")]
    [Export]
    public Godot.Collections.Dictionary<string, int> DailyItems { get; set; } = new();

    [Export]
    public int DailyStamina { get; set; }

    [Export(PropertyHint.MultilineText)]
    public string DailyText { get; set; } = string.Empty;

    /// <summary>Déjà pris aujourd'hui.</summary>
    [Export(PropertyHint.MultilineText)]
    public string DailyDone { get; set; } = string.Empty;

    public PackedScene? SceneFor(WorkStage stage) => stage switch { WorkStage.Done => DoneScene, WorkStage.Building => BuildingScene, _ => OpenScene };

    public WorkPlan ToPlan() => new(Id, Copper, Materials.ToDictionary(m => m.Key, m => m.Value), Days, After);
}
