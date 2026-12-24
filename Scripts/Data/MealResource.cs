using Godot;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Town;

namespace Isekai.Data;

/// <summary>Un plat chaud, à la carte d'une taverne : un petit avantage qui tient au corps jusqu'au lendemain.</summary>
[GlobalClass]
public partial class MealResource : Resource
{
    /// <summary>Identifiant stable (sauvegarde).</summary>
    [Export]
    public string Id { get; set; } = string.Empty;

    [Export]
    public string Name { get; set; } = string.Empty;

    [Export(PropertyHint.MultilineText)]
    public string Description { get; set; } = string.Empty;

    /// <summary>Prix, en pièces de cuivre.</summary>
    [Export]
    public int Price { get; set; } = 4;

    [Export]
    public int MaxHp { get; set; }

    [Export]
    public int Armor { get; set; }

    [Export]
    public int Power { get; set; }

    /// <summary>Vitesse de marche en plus, en pour cent.</summary>
    [Export]
    public int Speed { get; set; }

    /// <summary>Fatigue des combats : 0,8 pour se fatiguer de 20 % moins.</summary>
    [Export]
    public float Fatigue { get; set; } = 1f;

    public Meal ToMeal() => new(Id, new GearStats(MaxHp, Armor, Power, 0, Speed), Fatigue);
}
