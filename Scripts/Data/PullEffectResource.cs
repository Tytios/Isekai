using System.Collections.Generic;
using Godot;
using Isekai.Simulation.Cards;

namespace Isekai.Data;

/// <summary>Effet « Attirer » : la cible vient vers le lanceur. Description : <c>{pull}</c>.</summary>
[GlobalClass]
public partial class PullEffectResource : CardEffectResource
{
    [Export(PropertyHint.Range, "1,5")]
    public int Distance { get; set; } = 2;

    public override ICardEffect ToEffect(int level) => new PullEffect(Distance);

    public override void AddDescriptionValues(int level, Dictionary<string, int> values)
    {
        values["pull"] = Distance;
    }
}
