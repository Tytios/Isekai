using System.Collections.Generic;
using Godot;
using Isekai.Simulation.Cards;

namespace Isekai.Data;

/// <summary>Effet « Soin aux siens » : rend des PV au plus blessé, à portée et en vue. Description : <c>{heal}</c>.</summary>
[GlobalClass]
public partial class MendAllyEffectResource : CardEffectResource
{
    [Export(PropertyHint.Range, "1,200")]
    public int Amount { get; set; } = 4;

    [Export(PropertyHint.Range, "0,10")]
    public int AmountPerLevel { get; set; }

    [Export(PropertyHint.Range, "0,10")]
    public int Range { get; set; } = 3;

    public override ICardEffect ToEffect(int level) => new MendAllyEffect(Scaled(Amount, AmountPerLevel, level), Range);

    public override void AddDescriptionValues(int level, Dictionary<string, int> values) => values["heal"] = Scaled(Amount, AmountPerLevel, level);
}
