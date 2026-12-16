using System.Linq;
using Godot;
using Isekai.Simulation.Combat;

namespace Isekai.Data;

/// <summary>
/// Enchaînement offensif (§7.11), éditable dans <c>Data/Combos/*.tres</c> : une suite de cartes,
/// le coup offert, la condition de déblocage. Il se range dans l'arme qui le donne
/// (<see cref="WeaponResource.Combos"/>) : on ne le connaît que l'arme en main.
/// </summary>
[GlobalClass]
public partial class ComboResource : Resource
{
    // Définition partagée : l'affichage s'en sert pour retrouver la ressource d'un enchaînement.
    private ComboDefinition? _definition;

    [ExportGroup("Identité")]
    [Export]
    public string Id { get; set; } = string.Empty;

    [Export]
    public string Name { get; set; } = string.Empty;

    [Export(PropertyHint.MultilineText)]
    public string Description { get; set; } = string.Empty;

    /// <summary>Cartes à jouer d'affilée sur la même cible, dans l'ordre (déplacements permis entre elles).</summary>
    [ExportGroup("Règles")]
    [Export]
    public Godot.Collections.Array<CardResource> Sequence { get; set; } = new();

    /// <summary>Dégâts du coup offert, QTE réussi.</summary>
    [Export(PropertyHint.Range, "0,50")]
    public int Damage { get; set; } = 3;

    /// <summary>Dégâts du coup offert, QTE parfait.</summary>
    [Export(PropertyHint.Range, "0,50")]
    public int PerfectDamage { get; set; } = 5;

    /// <summary>Carte dont le niveau débloque l'enchaînement (vide : connu dès le départ).</summary>
    [ExportGroup("Déblocage")]
    [Export]
    public CardResource? UnlockCard { get; set; }

    [Export(PropertyHint.Range, "0,10")]
    public int UnlockLevel { get; set; }

    /// <summary>Caché : n'apparaît dans la file qu'une fois réussi une première fois.</summary>
    [Export]
    public bool Hidden { get; set; }

    /// <summary>Animation du coup offert.</summary>
    [ExportGroup("Affichage")]
    [Export]
    public string AnimationName { get; set; } = "Melee_1H_Attack_Slice_Diagonal";

    public ComboDefinition ToDefinition() => _definition ??= new ComboDefinition
    {
        Id = Id,
        Name = Name,
        Description = Description,
        Sequence = Sequence.Select(c => c.Id).ToArray(),
        Damage = Damage,
        PerfectDamage = PerfectDamage,
        Hidden = Hidden,
        UnlockCardId = UnlockCard?.Id ?? string.Empty,
        UnlockLevel = UnlockLevel,
    };
}
