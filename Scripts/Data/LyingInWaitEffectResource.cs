using System.Collections.Generic;
using Godot;
using Isekai.Simulation.Cards;

namespace Isekai.Data;

/// <summary>Effet « Coup préparé » : attend le premier ennemi qui vient à portée, aussi longtemps qu'il faut. Description : <c>{dmg}</c>.</summary>
[GlobalClass]
public partial class LyingInWaitEffectResource : CardEffectResource
{
    [Export(PropertyHint.Range, "0,99")]
    public int Amount { get; set; } = 8;

    [Export(PropertyHint.Range, "0,10")]
    public int AmountPerLevel { get; set; } = 1;

    /// <summary>Jusqu'où il porte, en cases.</summary>
    [Export(PropertyHint.Range, "1,4")]
    public int Reach { get; set; } = 1;

    /// <summary>De combien de cases il repousse. Description : <c>{push}</c>.</summary>
    [Export(PropertyHint.Range, "0,4")]
    public int Push { get; set; }

    /// <summary>PD qu'y laisse celui qu'il touche. Description : <c>{daze}</c>.</summary>
    [Export(PropertyHint.Range, "0,6")]
    public int Daze { get; set; }

    public override ICardEffect ToEffect(int level) => new LyingInWaitEffect(Scaled(Amount, AmountPerLevel, level), Reach, Push, Daze);

    public override void AddDescriptionValues(int level, Dictionary<string, int> values)
    {
        values["dmg"] = Scaled(Amount, AmountPerLevel, level);
        values["push"] = Push;
        values["daze"] = Daze;
    }
}
