using Godot;

namespace Isekai.Data;

/// <summary>
/// La taverne d'un village (notes de conception §10.5.1) : sa salle, son décor, ses airs, ses habitués.
/// Deux villages peuvent partager la même scène : la graine leur donne un décor différent.
/// </summary>
[GlobalClass]
public partial class TavernResource : Resource
{
    /// <summary>Nom sur l'enseigne (provisoire : le lore viendra de l'auteur).</summary>
    [Export]
    public string Name { get; set; } = string.Empty;

    /// <summary>Ce qui s'affiche la première fois qu'on pousse la porte.</summary>
    [Export(PropertyHint.MultilineText)]
    public string Welcome { get; set; } = string.Empty;

    /// <summary>La carte : des plats chauds, qui tiennent au corps jusqu'au lendemain.</summary>
    [Export]
    public Godot.Collections.Array<MealResource> Meals { get; set; } = new();

    /// <summary>L'intérieur (un <c>TavernView</c>).</summary>
    [Export]
    public PackedScene? Room { get; set; }

    /// <summary>Graine du décor : trophées, tableaux, tonneaux.</summary>
    [Export]
    public int DecorSeed { get; set; } = 1;

    /// <summary>Les airs de son barde.</summary>
    [Export]
    public Godot.Collections.Array<AudioStream> Repertoire { get; set; } = new();

    /// <summary>Les gens du pays qui la fréquentent.</summary>
    [Export]
    public Godot.Collections.Array<UnitVisualResource> Locals { get; set; } = new();
}
