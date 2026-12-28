using Godot;
using Isekai.Simulation.Progression;

namespace Isekai.Data;

/// <summary>Une arme ou un objet de main gauche (§7.1), éditable dans <c>Data/Weapons/*.tres</c>.</summary>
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

    /// <summary>Niveau demandé pour la prendre en main.</summary>
    [Export(PropertyHint.Range, "1,40")]
    public int Level { get; set; } = 1;

    /// <summary>Parade ajoutée à chaque carte qui en donne (bouclier).</summary>
    [Export(PropertyHint.Range, "0,20")]
    public int Block { get; set; }

    /// <summary>Dégâts ajoutés à chaque attaque (négatif : mauvaise lame).</summary>
    [Export(PropertyHint.Range, "-5,10")]
    public int Power { get; set; }

    /// <summary>Dégâts ajoutés à la magie : un bâton ou un grimoire la canalise.</summary>
    [Export(PropertyHint.Range, "0,10")]
    public int SpellPower { get; set; }

    /// <summary>Chance de coup critique, sur 100 (élevée à la dague).</summary>
    [Export(PropertyHint.Range, "0,60")]
    public int CritChance { get; set; }

    /// <summary>Solidité : cartes qu'on peut jouer avec avant qu'elle ne vaille plus grand-chose (0 : ne s'use pas).</summary>
    [Export(PropertyHint.Range, "0,2000")]
    public int Durability { get; set; }

    /// <summary>Prix d'une remise à neuf quand elle est au bout du rouleau, en cuivre.</summary>
    [Export(PropertyHint.Range, "0,100000")]
    public int FullRepairPrice { get; set; }

    /// <summary>Prix chez le marchand (0 : il n'en vend pas).</summary>
    [Export(PropertyHint.Range, "0,100000000,or_greater")]
    public int BuyPrice { get; set; }

    /// <summary>Ce que devient cette arme de fortune quand on la reprend (vide : elle ne s'améliore pas).</summary>
    [ExportGroup("Étape suivante")]
    [Export]
    public WeaponResource? NextStage { get; set; }

    /// <summary>Ce qu'il faut pour y arriver (identifiant de l'objet → quantité).</summary>
    [Export]
    public Godot.Collections.Dictionary<string, int> StageNeeds { get; set; } = new();

    /// <summary>Cartes à jouer avec elle avant de savoir quoi changer.</summary>
    [Export(PropertyHint.Range, "0,500")]
    public int StageUses { get; set; }

    [ExportGroup("Affichage")]
    [Export]
    public Texture2D? Icon { get; set; }

    /// <summary>Ce qu'on voit sur le personnage : en main, au fourreau ou dans le dos.</summary>
    [Export]
    public HeldItemResource? Look { get; set; }

    public WeaponDefinition ToDefinition() => new(Id, Name, Family, Slot, TwoHanded, System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Select(Cards, c => c.Id)));
}
