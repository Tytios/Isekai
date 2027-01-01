using Godot;
using Isekai.Simulation.Progression;

namespace Isekai.Data;

/// <summary>Un pas des premiers jours : quoi faire, à qui le raconter, ce qu'on y gagne (voir <see cref="FirstDays"/>).</summary>
[GlobalClass]
public partial class FirstDayResource : Resource
{
    [Export]
    public string Id { get; set; } = string.Empty;

    [Export]
    public FirstDeed Deed { get; set; }

    /// <summary>Ce qu'il y a à faire. {swap}, {skills}, {trades} : la touche choisie par le joueur.</summary>
    [Export]
    public string Goal { get; set; } = string.Empty;

    /// <summary>À qui le raconter : un habitant, ou « hilda ».</summary>
    [Export]
    public string Person { get; set; } = string.Empty;

    /// <summary>Le rappel, une fois que c'est fait.</summary>
    [Export]
    public string Errand { get; set; } = string.Empty;

    /// <summary>Ce que cette personne répond : elle explique la nouveauté suivante.</summary>
    [Export(PropertyHint.MultilineText)]
    public string Speech { get; set; } = string.Empty;

    /// <summary>Ce qu'en dit l'autre Hilda, si la première n'est plus là pour l'entendre (vide : la même chose).</summary>
    [Export(PropertyHint.MultilineText)]
    public string OtherSpeech { get; set; } = string.Empty;

    /// <summary>Pièces de cuivre.</summary>
    [Export(PropertyHint.Range, "0,500")]
    public int Coins { get; set; }

    [Export]
    public Godot.Collections.Array<ItemResource> Items { get; set; } = new();

    [Export]
    public WeaponResource? Weapon { get; set; }

    public FirstDay ToDay() => new(Id, Deed);
}
