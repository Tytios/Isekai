using System.Collections.Generic;
using Godot;
using Isekai.Simulation.Cards;

namespace Isekai.Data;

/// <summary>Effet « Parade » : absorbe des dégâts jusqu'au prochain tour du lanceur. Description : <c>{block}</c>.</summary>
[GlobalClass]
public partial class BlockEffectResource : CardEffectResource
{
    [Export(PropertyHint.Range, "0,99")]
    public int Amount { get; set; } = 5;

    [Export(PropertyHint.Range, "0,10")]
    public int AmountPerLevel { get; set; } = 1;

    public override ICardEffect ToEffect(int level) => new BlockEffect(Scaled(Amount, AmountPerLevel, level));

    public override void AddDescriptionValues(int level, Dictionary<string, int> values)
        => values["block"] = Scaled(Amount, AmountPerLevel, level);
}
