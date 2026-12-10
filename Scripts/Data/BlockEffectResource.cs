using Godot;
using Isekai.Simulation.Cards;

namespace Isekai.Data;

/// <summary>Effet « Parade » : absorbe des dégâts jusqu'au prochain tour du lanceur.</summary>
[GlobalClass]
public partial class BlockEffectResource : CardEffectResource
{
    [Export(PropertyHint.Range, "0,99")]
    public int Amount { get; set; } = 5;

    public override ICardEffect ToEffect() => new BlockEffect(Amount);
}
