using System.Collections.Generic;
using Godot;
using Isekai.Simulation.Cards;

namespace Isekai.Data;

/// <summary>Effet « Dégâts de zone » : frappe plusieurs ennemis d'un coup. Description : <c>{dmg}</c>.</summary>
[GlobalClass]
public partial class AreaDamageEffectResource : CardEffectResource
{
    [Export(PropertyHint.Range, "0,99")]
    public int Amount { get; set; } = 3;

    /// <summary>Dégâts en plus à chaque niveau de carte.</summary>
    [Export(PropertyHint.Range, "0,10")]
    public int AmountPerLevel { get; set; } = 1;

    /// <summary>Autour du lanceur (tourbillon), autour de la cible (boule de feu), en arc (fauchage) ou en ligne (embrochage).</summary>
    [Export]
    public AreaShape Shape { get; set; }

    /// <summary>Rayon, en cases (sans effet pour l'arc ; longueur de la ligne).</summary>
    [Export(PropertyHint.Range, "1,5")]
    public int Radius { get; set; } = 1;

    [Export]
    public bool IgnoresBlock { get; set; }

    public override ICardEffect ToEffect(int level) => new AreaDamageEffect(Scaled(Amount, AmountPerLevel, level), Shape, Radius, IgnoresBlock);

    public override void AddDescriptionValues(int level, Dictionary<string, int> values)
        => values["dmg"] = Scaled(Amount, AmountPerLevel, level);
}
