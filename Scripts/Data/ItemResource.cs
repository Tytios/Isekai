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

    /// <summary>Prix de rachat chez le marchand, en couronnes (0 : il n'en veut pas).</summary>
    [Export(PropertyHint.Range, "0,10000")]
    public int Price { get; set; }

    /// <summary>Prix de vente chez le marchand (0 : il n'en vend pas).</summary>
    [ExportGroup("Consommable")]
    [Export(PropertyHint.Range, "0,10000")]
    public int BuyPrice { get; set; }

    /// <summary>PV rendus quand on l'utilise (potion).</summary>
    [Export(PropertyHint.Range, "0,500")]
    public int HealHp { get; set; }

    /// <summary>Endurance récupérée quand on l'utilise (nourriture, §7.8).</summary>
    [Export(PropertyHint.Range, "0,100")]
    public int RestoreStamina { get; set; }

    /// <summary>Kit de campement : établit un camp à côté du héros (§7.1).</summary>
    [Export]
    public bool EstablishesCamp { get; set; }

    public ItemUse ToUse() => new(HealHp, RestoreStamina, EstablishesCamp);
}
