using System.Collections.Generic;
using Godot;
using Isekai.Simulation.Cards;

namespace Isekai.Data;

/// <summary>Effet « Riposte » d'une garde : un coup entièrement arrêté se paie. Description : <c>{riposte}</c> et <c>{push}</c>.</summary>
[GlobalClass]
public partial class RiposteEffectResource : CardEffectResource
{
    /// <summary>Dégâts rendus.</summary>
    [Export(PropertyHint.Range, "0,30")]
    public int Damage { get; set; } = 3;

    [Export(PropertyHint.Range, "0,10")]
    public int DamagePerLevel { get; set; }

    /// <summary>Cases dont l'attaquant est repoussé.</summary>
    [Export(PropertyHint.Range, "0,4")]
    public int Push { get; set; }

    /// <summary>Jusqu'où elle porte, en cases.</summary>
    [Export(PropertyHint.Range, "1,4")]
    public int Reach { get; set; } = 1;

    public override ICardEffect ToEffect(int level) => new RiposteEffect(Scaled(Damage, DamagePerLevel, level), Push, Reach);

    public override void AddDescriptionValues(int level, Dictionary<string, int> values)
    {
        values["riposte"] = Scaled(Damage, DamagePerLevel, level);
        values["push"] = Push;
    }
}
