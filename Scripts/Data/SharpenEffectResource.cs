using System.Collections.Generic;
using Godot;
using Isekai.Simulation.Cards;

namespace Isekai.Data;

/// <summary>Effet « Aiguiser » : dégâts d'arme en plus jusqu'à la fin du combat. Description : <c>{edge}</c>.</summary>
[GlobalClass]
public partial class SharpenEffectResource : CardEffectResource
{
    [Export(PropertyHint.Range, "1,10")]
    public int Amount { get; set; } = 2;

    public override ICardEffect ToEffect(int level) => new SharpenEffect(Amount);

    public override void AddDescriptionValues(int level, Dictionary<string, int> values) => values["edge"] = Amount;
}
