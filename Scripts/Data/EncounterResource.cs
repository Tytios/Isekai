using Godot;
using Isekai.Simulation.World;

namespace Isekai.Data;

/// <summary>Une rencontre de voyage sans combat : une petite scène au bord du chemin, et ce qu'on peut y faire.</summary>
[GlobalClass]
public partial class EncounterResource : Resource
{
    [Export]
    public string Id { get; set; } = string.Empty;

    /// <summary>Titre de la fenêtre.</summary>
    [Export]
    public string Title { get; set; } = string.Empty;

    /// <summary>Invite à l'écran (« aider quelqu'un d'embourbé »).</summary>
    [Export]
    public string Prompt { get; set; } = string.Empty;

    [Export(PropertyHint.MultilineText)]
    public string Text { get; set; } = string.Empty;

    /// <summary>Attend au bout d'une piste ; jamais tirée au hasard sur la route.</summary>
    [ExportGroup("Quand et où")]
    [Export]
    public bool OnTrail { get; set; }

    /// <summary>Quelle piste y mène.</summary>
    [Export]
    public TrailKind Trail { get; set; }

    [Export(PropertyHint.Range, "0,24")]
    public double FromHour { get; set; } = 6;

    /// <summary>Heure de fin ; plus petite que celle du début, la nuit passe minuit.</summary>
    [Export(PropertyHint.Range, "0,24")]
    public double ToHour { get; set; } = 20;

    /// <summary>Au bord d'une route ; sinon, loin d'elles.</summary>
    [Export]
    public bool ByRoad { get; set; }

    /// <summary>Décor de la scène.</summary>
    [ExportGroup("Scène")]
    [Export]
    public Godot.Collections.Array<PackedScene> Props { get; set; } = new();

    /// <summary>Place de chaque décor : x et y en mètres autour du centre, z en degrés.</summary>
    [Export]
    public Godot.Collections.Array<Vector3> PropSpots { get; set; } = new();

    /// <summary>Ce qui penche : inclinaison du premier décor, en degrés.</summary>
    [Export]
    public float Lean { get; set; }

    /// <summary>Qui attend là (personne, parfois).</summary>
    [Export]
    public Godot.Collections.Array<UnitVisualResource> People { get; set; } = new();

    [Export]
    public Godot.Collections.Array<Vector3> PeopleSpots { get; set; } = new();

    /// <summary>De combien ils sont enfoncés dans le sol, en mètres (pris sous un éboulement).</summary>
    [Export(PropertyHint.Range, "0,2")]
    public float Sunk { get; set; }

    [ExportGroup("Choix")]
    [Export]
    public Godot.Collections.Array<EncounterChoiceResource> Choices { get; set; } = new();

    public EncounterPlan ToPlan() => new(Id, FromHour, ToHour, ByRoad);
}
