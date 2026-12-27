using System.Collections.Generic;
using Godot;
using Isekai.Simulation.Cards;

namespace Isekai.Data;

/// <summary>Effet « Courant » : la foudre court dans l'eau que touche la cible (§7.14). Description : <c>{current}</c>.</summary>
[GlobalClass]
public partial class CurrentEffectResource : CardEffectResource
{
    [Export(PropertyHint.Range, "0,60")]
    public int Amount { get; set; } = 2;

    [Export(PropertyHint.Range, "0,20")]
    public int AmountPerLevel { get; set; } = 1;

    private int At(int level) => Amount + (AmountPerLevel * (level - 1));

    public override ICardEffect ToEffect(int level) => new CurrentEffect(At(level));

    public override void AddDescriptionValues(int level, Dictionary<string, int> values) => values["current"] = At(level);
}
