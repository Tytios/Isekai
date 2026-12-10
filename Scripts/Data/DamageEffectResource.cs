using Godot;
using Isekai.Simulation.Cards;

namespace Isekai.Data;

/// <summary>Effet « Dégâts » : retire des PV à la cible.</summary>
[GlobalClass]
public partial class DamageEffectResource : CardEffectResource
{
    [Export(PropertyHint.Range, "0,99")]
    public int Amount { get; set; } = 4;

    public override ICardEffect ToEffect() => new DamageEffect(Amount);
}
