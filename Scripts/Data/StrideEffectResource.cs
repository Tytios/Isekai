using System.Collections.Generic;
using Godot;
using Isekai.Simulation.Cards;

namespace Isekai.Data;

/// <summary>Effet « Pas de plus » pour ce tour. Description : <c>{steps}</c>.</summary>
[GlobalClass]
public partial class StrideEffectResource : CardEffectResource
{
    [Export(PropertyHint.Range, "1,6")]
    public int Steps { get; set; } = 3;

    public override ICardEffect ToEffect(int level) => new StrideEffect(Steps);

    public override void AddDescriptionValues(int level, Dictionary<string, int> values)
    {
        values["steps"] = Steps;
    }
}
