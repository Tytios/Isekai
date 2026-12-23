using System.Collections.Generic;
using Godot;
using Isekai.Simulation.Cards;

namespace Isekai.Data;

/// <summary>Effet « Soin » : rend des PV au lanceur. Description : <c>{heal}</c>.</summary>
[GlobalClass]
public partial class HealEffectResource : CardEffectResource
{
    [Export(PropertyHint.Range, "1,200")]
    public int Amount { get; set; } = 8;

    public override ICardEffect ToEffect(int level) => new HealEffect(Amount);

    public override void AddDescriptionValues(int level, Dictionary<string, int> values) => values["heal"] = Amount;
}
