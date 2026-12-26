using System.Collections.Generic;
using Godot;
using Isekai.Simulation.Cards;

namespace Isekai.Data;

/// <summary>Effet « Lance en arrêt » : frappe et arrête le premier ennemi qui approche avant le prochain tour. Description : <c>{dmg}</c>.</summary>
[GlobalClass]
public partial class BraceEffectResource : CardEffectResource
{
    [Export(PropertyHint.Range, "0,99")]
    public int Amount { get; set; } = 7;

    [Export(PropertyHint.Range, "0,10")]
    public int AmountPerLevel { get; set; } = 1;

    public override ICardEffect ToEffect(int level) => new BraceEffect(Scaled(Amount, AmountPerLevel, level));

    public override void AddDescriptionValues(int level, Dictionary<string, int> values)
        => values["dmg"] = Scaled(Amount, AmountPerLevel, level);
}
