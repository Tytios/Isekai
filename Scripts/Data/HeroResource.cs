using Godot;

namespace Isekai.Data;

/// <summary>Le héros : caractéristiques de départ, cartes de l'arme et deck préparé.</summary>
[GlobalClass]
public partial class HeroResource : Resource
{
    [Export]
    public string Name { get; set; } = "Héros";

    /// <summary>Photo du personnage, prise en jeu ; affichée dans le panneau du héros.</summary>
    [Export]
    public Texture2D? Portrait { get; set; }

    /// <summary>Niveau de départ du personnage.</summary>
    [Export(PropertyHint.Range, "1,100")]
    public int Level { get; set; } = 1;

    /// <summary>PV maximum au niveau 1 ; chaque niveau en ajoute (voir progression_rules.tres).</summary>
    [Export(PropertyHint.Range, "1,999")]
    public int MaxHp { get; set; } = 30;

    /// <summary>Usure de sa première arme (0,8 : elle est presque finie). La réparer est son premier vrai achat.</summary>
    [Export(PropertyHint.Range, "0,1")]
    public float WeaponWear { get; set; }

    [Export(PropertyHint.Range, "1,30")]
    public int DecisionPoints { get; set; } = 10;

    /// <summary>Pas par tour de combat, à part des PD (§7.4).</summary>
    [Export(PropertyHint.Range, "1,8")]
    public int Pace { get; set; } = 3;

    /// <summary>Armes possédées au départ (§7.1) ; leurs cartes forment la collection de départ.</summary>
    [Export]
    public Godot.Collections.Array<WeaponResource> Weapons { get; set; } = new();

    /// <summary>Arme portée au départ (parmi <see cref="Weapons"/>).</summary>
    [Export]
    public WeaponResource? MainHand { get; set; }

    /// <summary>Main secondaire au départ (bouclier ; facultatif).</summary>
    [Export]
    public WeaponResource? OffHand { get; set; }

    /// <summary>Cartes hybrides que le héros peut débloquer (§6 : synergies).</summary>
    [Export]
    public Godot.Collections.Array<HybridCardResource> Hybrids { get; set; } = new();

    /// <summary>Le deck de départ (3 cartes, choisies parmi celles de l'arme) ; il se modifie ensuite au feu de camp.</summary>
    [Export]
    public Godot.Collections.Array<CardResource> Deck { get; set; } = new();

    [Export]
    public UnitVisualResource? Visual { get; set; }
}
