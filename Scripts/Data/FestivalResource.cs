using Godot;
using Isekai.Simulation.Town;
using Isekai.Simulation.World;

namespace Isekai.Data;

/// <summary>La fête d'une saison au village : son décor, ce qu'on en dit, ce qu'on y mange, son jeu et son marchand.</summary>
[GlobalClass]
public partial class FestivalResource : Resource
{
    [Export]
    public Season Season { get; set; }

    /// <summary>La même à chaque saison : le village n'a que celle-là.</summary>
    [Export]
    public bool EverySeason { get; set; }

    public bool IsIn(Season season) => EverySeason || Season == season;

    [Export]
    public string Name { get; set; } = string.Empty;

    /// <summary>Le décor, dans le repère du village. Ses <c>Places</c> : feast_0… (les gens), feast_stage, feast_stall.</summary>
    [Export]
    public PackedScene? Scene { get; set; }

    /// <summary>Les jours d'avant, ce qu'en disent les gens. {quand} : « demain », « après-demain ».</summary>
    [Export]
    public string[] Coming { get; set; } = System.Array.Empty<string>();

    /// <summary>Ce que disent les gens pendant la fête.</summary>
    [Export]
    public string[] Hello { get; set; } = System.Array.Empty<string>();

    [Export]
    public Godot.Collections.Array<MealResource> Dishes { get; set; } = new();

    [ExportGroup("Gens de passage")]
    [Export]
    public VillagerResource? Merchant { get; set; }

    [Export]
    public string MerchantHello { get; set; } = string.Empty;

    /// <summary>Ce qu'il a apporté, et combien.</summary>
    [Export]
    public Godot.Collections.Dictionary<string, int> Goods { get; set; } = new();

    [Export]
    public VillagerResource? Musician { get; set; }

    [Export]
    public Godot.Collections.Array<AudioStream> Tunes { get; set; } = new();

    /// <summary>Gens des fermes d'alentour, venus pour la journée : ils font nombre.</summary>
    [Export]
    public Godot.Collections.Array<UnitVisualResource> Crowd { get; set; } = new();

    [ExportGroup("Jeu d'adresse")]
    [Export]
    public string GameName { get; set; } = string.Empty;

    [Export(PropertyHint.MultilineText)]
    public string GameText { get; set; } = string.Empty;

    /// <summary>Bouton pour lâcher (« LANCER »).</summary>
    [Export]
    public string GameVerb { get; set; } = "LANCER";

    [Export]
    public float GameSpeed { get; set; } = 1.4f;

    [Export]
    public int GameAcross { get; set; } = 1;

    [Export]
    public int GameDown { get; set; } = 2;

    /// <summary>Le prix du gagnant.</summary>
    [Export]
    public string Prize { get; set; } = string.Empty;

    /// <summary>Le meilleur du village, celui qu'il faut battre.</summary>
    [Export]
    public string Champion { get; set; } = string.Empty;

    public FairRules ToRules() => new(GameSpeed, GameAcross, GameDown);
}
