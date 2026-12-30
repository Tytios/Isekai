using Godot;
using Isekai.Simulation.World;

namespace Isekai.Data;

/// <summary>Ce qu'un lieu de croyance donne, une fois par jour. Jamais une force : un souffle, ou un renseignement.</summary>
public enum ShrineGift
{
    /// <summary>Un peu d'endurance.</summary>
    Rest,

    /// <summary>La plante la plus proche.</summary>
    Plant,

    /// <summary>Un coin où le poisson remue.</summary>
    Fish,

    /// <summary>Le filon le plus proche.</summary>
    Ore,

    /// <summary>Un lieu pas encore vu.</summary>
    Place,

    /// <summary>Le temps qui vient.</summary>
    Weather,
}

/// <summary>
/// Un lieu de croyance, éditable dans <c>Data/Shrines/*.tres</c> : la Spire d'Élumine, seule religion à avoir ses lieux de
/// culte, ou le petit autel d'un dieu sans religion.
/// </summary>
[GlobalClass]
public partial class ShrineResource : Resource
{
    [Export]
    public string Id { get; set; } = string.Empty;

    /// <summary>Le nom, en haut de la fenêtre.</summary>
    [Export]
    public string Name { get; set; } = string.Empty;

    /// <summary>Rayon du sol de pierre, en mètres (sanctuaires couverts) : l'herbe n'y pousse pas.</summary>
    [Export]
    public float Floor { get; set; }

    /// <summary>Vrai pour un vrai lieu de culte : il se voit de loin et porte son nom sur la carte.</summary>
    [Export]
    public bool IsTemple { get; set; }

    [Export]
    public PackedScene? Model { get; set; }

    [ExportGroup("Place")]
    [Export]
    public ShrineGround Ground { get; set; }

    /// <summary>Dalles après le bord du village, au plus près et au plus loin.</summary>
    [Export(PropertyHint.Range, "1,20")]
    public int Near { get; set; } = 2;

    [Export(PropertyHint.Range, "2,30")]
    public int Far { get; set; } = 10;

    /// <summary>On n'y marche pas dessus, à moins de cette distance (m). Sans effet sur la Spire, où l'on entre.</summary>
    [Export(PropertyHint.Range, "0.3,3")]
    public float Girth { get; set; } = 1f;

    [ExportGroup("Geste")]
    [Export]
    public ShrineGift Gift { get; set; }

    /// <summary>Endurance rendue (repos seulement).</summary>
    [Export(PropertyHint.Range, "0,30")]
    public int Stamina { get; set; }

    /// <summary>Pièces de cuivre laissées.</summary>
    [Export(PropertyHint.Range, "0,20")]
    public int Price { get; set; }

    /// <summary>Bénédiction mineure du petit dieu, une fois par jour quel que soit l'autel.</summary>
    [Export]
    public Boon Boon { get; set; }

    /// <summary>Son nom à l'écran, en un mot : « Bénédiction : lac ».</summary>
    [Export]
    public string BoonName { get; set; } = string.Empty;

    /// <summary>Son effet, en quelques mots, montré avant l'offrande et après.</summary>
    [Export]
    public string BoonText { get; set; } = string.Empty;

    /// <summary>Le mot à côté de la touche.</summary>
    [Export]
    public string Word { get; set; } = string.Empty;

    [Export]
    public string Text { get; set; } = string.Empty;

    [Export]
    public string Choice { get; set; } = string.Empty;

    /// <summary>La réponse. {quoi} et {lieu} (ou le moment, pour le temps).</summary>
    [Export]
    public string Answer { get; set; } = string.Empty;

    /// <summary>Rien à dire aujourd'hui.</summary>
    [Export]
    public string Silence { get; set; } = string.Empty;

    /// <summary>Déjà venu aujourd'hui.</summary>
    [Export]
    public string Later { get; set; } = string.Empty;

    public ShrineNeed ToNeed() => new(Id, Ground, Near, Far);
}
