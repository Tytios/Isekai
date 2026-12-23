using System.Collections.Generic;
using Godot;
using Isekai.Simulation.Cards;

namespace Isekai.Data;

/// <summary>Effet « Remède » : retire des cartes de statut, la main d'abord. Description : <c>{cure}</c>.</summary>
[GlobalClass]
public partial class CureStatusEffectResource : CardEffectResource
{
    [Export(PropertyHint.Range, "1,20")]
    public int Count { get; set; } = 1;

    public override ICardEffect ToEffect(int level) => new CureStatusEffect(Count);

    public override void AddDescriptionValues(int level, Dictionary<string, int> values) => values["cure"] = Count;
}
