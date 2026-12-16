using Godot;
using Isekai.Simulation.Progression;

namespace Isekai.Data;

/// <summary>Une arme ou un bouclier (§7.1), éditable dans <c>Data/Weapons/*.tres</c>.</summary>
[GlobalClass]
public partial class WeaponResource : Resource
{
    [Export]
    public string Id { get; set; } = string.Empty;

    [Export]
    public string Name { get; set; } = string.Empty;

    [Export(PropertyHint.MultilineText)]
    public string Description { get; set; } = string.Empty;

    /// <summary>Famille des cartes données (les cartes portent la même dans <see cref="CardResource.Family"/>).</summary>
    [Export]
    public string Family { get; set; } = string.Empty;

    [Export]
    public EquipSlot Slot { get; set; } = EquipSlot.MainHand;

    /// <summary>Arme à deux mains (arc) : pas de bouclier avec elle.</summary>
    [Export]
    public bool TwoHanded { get; set; }

    /// <summary>Cartes données (6 pour une arme, 3 pour un bouclier).</summary>
    [Export]
    public Godot.Collections.Array<CardResource> Cards { get; set; } = new();

    /// <summary>Enchaînements offensifs de l'arme (§7.11) : un de base, d'autres à débloquer.</summary>
    [Export]
    public Godot.Collections.Array<ComboResource> Combos { get; set; } = new();

    /// <summary>Prix chez le marchand (0 : il n'en vend pas).</summary>
    [Export(PropertyHint.Range, "0,10000")]
    public int BuyPrice { get; set; }

    [ExportGroup("Affichage")]
    [Export]
    public Texture2D? Icon { get; set; }

    /// <summary>Modèle tenu en main.</summary>
    [Export]
    public PackedScene? Model { get; set; }

    /// <summary>Os où accrocher le modèle (« handslot.r », « handslot.l »).</summary>
    [Export]
    public string Bone { get; set; } = "handslot.r";

    /// <summary>Animation de repos en combat avec cette arme (vide : celle du personnage).</summary>
    [Export]
    public string IdleAnimation { get; set; } = string.Empty;

    public WeaponDefinition ToDefinition() => new(Id, Name, Family, Slot, TwoHanded, System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Select(Cards, c => c.Id)));
}
