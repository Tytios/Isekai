using System.Collections.Generic;
using Godot;
using Isekai.Simulation.Cards;

namespace Isekai.Data;

/// <summary>Effet « Comme un mur » : dégâts, plus la parade du lanceur. Description : <c>{dmg}</c>, <c>{cap}</c>.</summary>
[GlobalClass]
public partial class BulwarkEffectResource : CardEffectResource
{
    [Export(PropertyHint.Range, "0,99")]
    public int Amount { get; set; } = 3;

    [Export(PropertyHint.Range, "0,99")]
    public int Cap { get; set; } = 6;

    public override ICardEffect ToEffect(int level) => new BulwarkEffect(Amount, Cap);

    public override void AddDescriptionValues(int level, Dictionary<string, int> values)
    {
        values["dmg"] = Amount;
        values["cap"] = Cap;
    }
}
