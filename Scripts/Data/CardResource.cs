using System.Linq;
using Godot;
using Isekai.Simulation.Cards;

namespace Isekai.Data;

/// <summary>
/// Une carte, éditable dans l'inspecteur de Godot (fichiers <c>Data/Cards/*.tres</c>).
/// Ajouter une carte = créer une ressource et y empiler des effets, sans programmer.
/// </summary>
[GlobalClass]
public partial class CardResource : Resource
{
    private CardDefinition? _definition;

    [ExportGroup("Identité")]
    [Export]
    public string Id { get; set; } = string.Empty;

    [Export]
    public string Name { get; set; } = string.Empty;

    [Export(PropertyHint.MultilineText)]
    public string Description { get; set; } = string.Empty;

    [Export]
    public CardKind Kind { get; set; } = CardKind.Attack;

    [ExportGroup("Règles")]
    [Export]
    public CardTargeting Targeting { get; set; } = CardTargeting.Enemy;

    [Export(PropertyHint.Range, "0,20")]
    public int Cost { get; set; } = 4;

    [Export(PropertyHint.Range, "0,12")]
    public int MinRange { get; set; } = 1;

    [Export(PropertyHint.Range, "0,12")]
    public int MaxRange { get; set; } = 1;

    [Export]
    public bool RequiresLineOfSight { get; set; } = true;

    [Export]
    public bool EndsTurn { get; set; }

    [Export]
    public bool ExhaustOnPlay { get; set; }

    [Export]
    public Godot.Collections.Array<CardEffectResource> Effects { get; set; } = new();

    [ExportGroup("Statut en main")]
    [Export(PropertyHint.Range, "1,4")]
    public int InHandMoveCostMultiplier { get; set; } = 1;

    [Export(PropertyHint.Range, "0,5")]
    public int InHandAttackCostBonus { get; set; }

    [Export(PropertyHint.Range, "0,20")]
    public int InHandDamagePerTurn { get; set; }

    /// <summary>Animation du lanceur quand la carte est jouée (vide = aucune).</summary>
    [ExportGroup("Affichage")]
    [Export]
    public string AnimationName { get; set; } = string.Empty;

    /// <summary>Animation quand l'effet différé se déclenche (coup préparé).</summary>
    [Export]
    public string DelayedAnimationName { get; set; } = string.Empty;

    /// <summary>
    /// Définition pour la simulation. Mise en cache : une ressource chargée est partagée,
    /// donc toutes les cartes « Coup droit » pointent vers la même définition.
    /// </summary>
    public CardDefinition ToDefinition() => _definition ??= new CardDefinition
    {
        Id = Id,
        Name = Name,
        Description = Description,
        Kind = Kind,
        Targeting = Targeting,
        Cost = Cost,
        MinRange = MinRange,
        MaxRange = MaxRange,
        RequiresLineOfSight = RequiresLineOfSight,
        EndsTurn = EndsTurn,
        ExhaustOnPlay = ExhaustOnPlay,
        Effects = Effects.Select(e => e.ToEffect()).ToArray(),
        InHandMoveCostMultiplier = InHandMoveCostMultiplier,
        InHandAttackCostBonus = InHandAttackCostBonus,
        InHandDamagePerTurn = InHandDamagePerTurn,
    };
}
