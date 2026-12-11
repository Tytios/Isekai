using Godot;

namespace Isekai.Data;

/// <summary>Le héros : caractéristiques de départ, cartes de l'arme et deck préparé.</summary>
[GlobalClass]
public partial class HeroResource : Resource
{
    [Export]
    public string Name { get; set; } = "Héros";

    /// <summary>Portrait carré (<c>Assets/Textures/Portraits/</c>), affiché dans le panneau du héros.</summary>
    [Export]
    public Texture2D? Portrait { get; set; }

    /// <summary>Niveau de départ du personnage.</summary>
    [Export(PropertyHint.Range, "1,100")]
    public int Level { get; set; } = 1;

    /// <summary>PV maximum au niveau 1 ; chaque niveau en ajoute (voir progression_rules.tres).</summary>
    [Export(PropertyHint.Range, "1,999")]
    public int MaxHp { get; set; } = 30;

    [Export(PropertyHint.Range, "1,30")]
    public int DecisionPoints { get; set; } = 10;

    /// <summary>Les cartes données par l'arme portée (§7.1 : 6 par arme).</summary>
    [Export]
    public Godot.Collections.Array<CardResource> WeaponCards { get; set; } = new();

    /// <summary>Le deck de départ (3 cartes, choisies parmi celles de l'arme) ; il se modifie ensuite au feu de camp.</summary>
    [Export]
    public Godot.Collections.Array<CardResource> Deck { get; set; } = new();

    [Export]
    public UnitVisualResource? Visual { get; set; }
}
