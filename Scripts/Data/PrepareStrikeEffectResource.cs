using System.Collections.Generic;
using Godot;
using Isekai.Simulation.Cards;

namespace Isekai.Data;

/// <summary>Effet « Coup préparé » : frappe au début du prochain tour si la cible est encore à portée. Description : <c>{dmg}</c>.</summary>
[GlobalClass]
public partial class PrepareStrikeEffectResource : CardEffectResource
{
    [Export(PropertyHint.Range, "0,99")]
    public int Amount { get; set; } = 10;

    [Export(PropertyHint.Range, "0,10")]
    public int AmountPerLevel { get; set; } = 2;

    public override ICardEffect ToEffect(int level) => new PrepareStrikeEffect(Scaled(Amount, AmountPerLevel, level));

    public override void AddDescriptionValues(int level, Dictionary<string, int> values)
        => values["dmg"] = Scaled(Amount, AmountPerLevel, level);
}
