using Godot;
using Isekai.Simulation.Progression;

namespace Isekai.Data;

/// <summary>Un objet du sac (matériau de butin…), éditable dans <c>Data/Items/*.tres</c>.</summary>
[GlobalClass]
public partial class ItemResource : Resource
{
    [Export]
    public string Id { get; set; } = string.Empty;

    [Export]
    public string Name { get; set; } = string.Empty;

    [Export(PropertyHint.MultilineText)]
    public string Description { get; set; } = string.Empty;

    /// <summary>Icône carrée (<c>Assets/Textures/Items/</c>).</summary>
    [Export]
    public Texture2D? Icon { get; set; }

    /// <summary>Prix de rachat chez le marchand, en cuivre (0 : il n'en veut pas).</summary>
    [Export(PropertyHint.Range, "0,100000000,or_greater")]
    public int Price { get; set; }

    /// <summary>Poids d'une unité, en kilos (voir <see cref="Burden"/>).</summary>
    [Export(PropertyHint.Range, "0,200,0.1")]
    public float Weight { get; set; } = 0.5f;

    /// <summary>Prix de vente chez le marchand (0 : il n'en vend pas).</summary>
    [ExportGroup("Consommable")]
    [Export(PropertyHint.Range, "0,100000000,or_greater")]
    public int BuyPrice { get; set; }

    /// <summary>PV rendus quand on l'utilise (potion).</summary>
    [Export(PropertyHint.Range, "0,500")]
    public int HealHp { get; set; }

    /// <summary>Se pose sur une plaie : le geste se voit, et la main reste bandée un temps.</summary>
    [Export]
    public bool IsDressing { get; set; }

    /// <summary>Endurance récupérée quand on l'utilise (nourriture, §7.8).</summary>
    [Export(PropertyHint.Range, "0,100")]
    public int RestoreStamina { get; set; }

    /// <summary>Ça se mange : de quoi souper au bivouac.</summary>
    [Export]
    public bool IsFood { get; set; }

    /// <summary>Camelote : ça ne sert à rien d'autre qu'à être vendu, d'un bloc, au marchand.</summary>
    [Export]
    public bool IsJunk { get; set; }

    /// <summary>Ce qu'on entend quand on s'en sert.</summary>
    public Isekai.Core.Sfx UseSound => TeachesRecipe ? Isekai.Core.Sfx.Page : Mends > 0f ? Isekai.Core.Sfx.Craft : IsDressing ? Isekai.Core.Sfx.Bandage : IsFood ? Isekai.Core.Sfx.Eat : EstablishesCamp ? Isekai.Core.Sfx.Equip : Isekai.Core.Sfx.Drink;

    /// <summary>Kit de campement : établit un camp à côté du héros (§7.1).</summary>
    [Export]
    public bool EstablishesCamp { get; set; }

    /// <summary>Carte jouable en combat quand l'objet est accroché à la ceinture (sinon il ne s'utilise qu'en exploration).</summary>
    [Export]
    public CardResource? CombatCard { get; set; }

    /// <summary>Recette rare : l'étudier apprend une recette secrète.</summary>
    /// <summary>Canne à pêche : largeur de la bande à viser (1 : la canne de base ; 0 : ce n'en est pas une).</summary>
    [Export(PropertyHint.Range, "0,3,0.05")]
    public float RodReach { get; set; }

    /// <summary>Appât : sans lui, rien ne mord.</summary>
    [Export]
    public bool IsBait { get; set; }

    [Export]
    public bool TeachesRecipe { get; set; }

    /// <summary>Trousse d'entretien : part de solidité rendue à la pièce la plus abîmée (0 : ne répare rien).</summary>
    [Export(PropertyHint.Range, "0,1,0.05")]
    public float Mends { get; set; }

    /// <summary>Quantité remise chaque jour à l'étal du marchand qui en vend.</summary>
    [Export(PropertyHint.Range, "1,20")]
    public int DailyStock { get; set; } = 3;

    /// <summary>Pièce d'équipement (aucune : objet ordinaire).</summary>
    [ExportGroup("Équipement")]
    [Export]
    public GearKind Gear { get; set; }

    /// <summary>Niveau demandé pour la porter.</summary>
    [Export(PropertyHint.Range, "1,40")]
    public int Level { get; set; } = 1;

    [Export(PropertyHint.Range, "0,50")]
    public int MaxHp { get; set; }

    /// <summary>Dégâts retirés à chaque coup reçu.</summary>
    [Export(PropertyHint.Range, "0,10")]
    public int Armor { get; set; }

    /// <summary>Dégâts ajoutés à chaque attaque.</summary>
    [Export(PropertyHint.Range, "0,10")]
    public int Power { get; set; }

    [Export(PropertyHint.Range, "0,5")]
    public int DecisionPoints { get; set; }

    /// <summary>Vitesse de marche en plus (%).</summary>
    [Export(PropertyHint.Range, "0,50")]
    public int Speed { get; set; }

    /// <summary>Emplacements d'utilitaires (ceinture) : autant de cartes de consommables en combat.</summary>
    [Export(PropertyHint.Range, "0,6")]
    public int BeltSlots { get; set; }

    /// <summary>Solidité : coups qu'elle encaisse avant de ne plus protéger qu'à moitié (0 : ne s'use pas).</summary>
    [Export(PropertyHint.Range, "0,2000")]
    public int Solidity { get; set; }

    /// <summary>Prix d'une remise à neuf quand elle est au bout du rouleau, en cuivre.</summary>
    [Export(PropertyHint.Range, "0,100000")]
    public int FullRepairPrice { get; set; }

    /// <summary>Pièce rare : ce qu'elle change à la façon de se battre (§7.19).</summary>
    [Export]
    public GearKnack Knack { get; set; }

    /// <summary>De combien.</summary>
    [Export(PropertyHint.Range, "0,20")]
    public int KnackAmount { get; set; }

    public bool IsRare => Knack != GearKnack.None;

    public GearDefinition ToGear() => new(Id, Gear, new GearStats(MaxHp, Armor, Power, DecisionPoints, Speed, BeltSlots), Knack, KnackAmount, Level);

    public ItemUse ToUse() => new(HealHp, RestoreStamina, EstablishesCamp);
}
