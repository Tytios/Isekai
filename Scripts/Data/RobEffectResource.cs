using System.Collections.Generic;
using Godot;
using Isekai.Simulation.Cards;

namespace Isekai.Data;

/// <summary>Effet « Racket » : la cible aura moins de PD à son prochain tour. Description : <c>{rob}</c>.</summary>
[GlobalClass]
public partial class RobEffectResource : CardEffectResource
{
    [Export(PropertyHint.Range, "1,9")]
    public int Points { get; set; } = 2;

    public override ICardEffect ToEffect(int level) => new RobEffect(Points);

    public override void AddDescriptionValues(int level, Dictionary<string, int> values)
    {
        values["rob"] = Points;
    }
}
