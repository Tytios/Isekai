using Godot;
using Isekai.Simulation.Progression;

namespace Isekai.Data;

/// <summary>Ce qu'un ensemble apporte à partir de tant de pièces portées.</summary>
[GlobalClass]
public partial class GearSetBonusResource : Resource
{
    [Export(PropertyHint.Range, "2,8")]
    public int Pieces { get; set; } = 3;

    [Export(PropertyHint.Range, "0,50")]
    public int MaxHp { get; set; }

    [Export(PropertyHint.Range, "0,10")]
    public int Armor { get; set; }

    [Export(PropertyHint.Range, "0,10")]
    public int Power { get; set; }

    [Export(PropertyHint.Range, "0,50")]
    public int Speed { get; set; }

    [Export]
    public GearKnack Knack { get; set; }

    [Export(PropertyHint.Range, "0,20")]
    public int KnackAmount { get; set; }

    public GearSetBonus ToBonus() => new(Pieces, new GearStats(MaxHp, Armor, Power, Speed: Speed), Knack, KnackAmount);
}
