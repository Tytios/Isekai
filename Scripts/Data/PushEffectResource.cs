using System.Collections.Generic;
using Godot;
using Isekai.Simulation.Cards;

namespace Isekai.Data;

/// <summary>Effet « Repousser » : la cible recule, et le décor fait le reste (§7.14). Description : <c>{push}</c>.</summary>
[GlobalClass]
public partial class PushEffectResource : CardEffectResource
{
    /// <summary>Cases de recul.</summary>
    [Export(PropertyHint.Range, "1,4")]
    public int Distance { get; set; } = 1;

    /// <summary>Carte sans cible (secousse) : ennemis repoussés autour du lanceur, en cases.</summary>
    [Export(PropertyHint.Range, "1,4")]
    public int Radius { get; set; } = 1;

    public override ICardEffect ToEffect(int level) => new PushEffect(Distance, Radius);

    public override void AddDescriptionValues(int level, Dictionary<string, int> values) => values["push"] = Distance;
}
