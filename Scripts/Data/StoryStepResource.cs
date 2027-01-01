using System.Linq;
using Godot;
using Isekai.Simulation.Town;

namespace Isekai.Data;

/// <summary>Une étape d'histoire : quelqu'un à qui parler, ou une petite scène quelque part dans le monde.</summary>
[GlobalClass]
public partial class StoryStepResource : Resource
{
    [Export]
    public string Id { get; set; } = string.Empty;

    /// <summary>À faire, pour le carnet (« Demander à Garin ce qu'est devenu Aubin »).</summary>
    [Export]
    public string Goal { get; set; } = string.Empty;

    /// <summary>L'habitant à qui parler (vide : un endroit, voir <see cref="Scene"/>).</summary>
    [Export]
    public string Villager { get; set; } = string.Empty;

    /// <summary>Sujet à aborder avec l'habitant (libellé du choix).</summary>
    [Export]
    public string Topic { get; set; } = string.Empty;

    [Export(PropertyHint.MultilineText)]
    public string Text { get; set; } = string.Empty;

    /// <summary>Village où vit celui à qui parler (vide : celui de l'histoire).</summary>
    [Export]
    public string Village { get; set; } = string.Empty;

    /// <summary>Objet d'une maison où l'étape se lit : « maison/interaction » (« home_library/Book »).</summary>
    [Export]
    public string Spot { get; set; } = string.Empty;

    [ExportGroup("Endroit")]
    [Export]
    public StorySceneResource? Scene { get; set; }

    /// <summary>Espèce à vaincre avant de pouvoir choisir.</summary>
    [ExportGroup("Chasse")]
    [Export]
    public MonsterResource? Prey { get; set; }

    [Export(PropertyHint.Range, "0,20")]
    public int PreyCount { get; set; }

    /// <summary>Ce qu'on entend tant que la chasse n'est pas faite.</summary>
    [Export(PropertyHint.MultilineText)]
    public string Waiting { get; set; } = string.Empty;

    /// <summary>Donjon dont il faut avoir battu le maître : l'étape se lit alors à son entrée.</summary>
    [ExportGroup("Donjon")]
    [Export]
    public string Dungeon { get; set; } = string.Empty;

    /// <summary>Étage d'où il faut être remonté (0 : le maître d'en haut suffit).</summary>
    [Export(PropertyHint.Range, "0,9")]
    public int Floor { get; set; }

    /// <summary>Invite à l'entrée du donjon (« lire le talon »).</summary>
    [Export]
    public string Prompt { get; set; } = string.Empty;

    /// <summary>Épreuve d'ordre : niveaux à affronter au moins, en un combat (0 : pas une épreuve).</summary>
    [Export(PropertyHint.Range, "0,60")]
    public int TrialLevels { get; set; }

    public bool IsTrial => TrialLevels > 0;

    [ExportGroup("Enquête")]
    [Export]
    public Godot.Collections.Array<StoryLeadResource> Leads { get; set; } = new();

    /// <summary>Pistes à suivre avant de pouvoir conclure.</summary>
    [Export(PropertyHint.Range, "0,9")]
    public int Enough { get; set; }

    [ExportGroup("Choix")]
    [Export]
    public Godot.Collections.Array<StoryChoiceResource> Choices { get; set; } = new();

    public StoryStepPlan ToPlan() => new(Id, Choices.Select(c => c.ToPlan()).ToList()) { Prey = Prey?.Id ?? string.Empty, PreyCount = PreyCount, Leads = Leads.Select(l => l.ToPlan()).ToList(), Enough = Enough };
}
