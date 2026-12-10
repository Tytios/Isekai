using Godot;
using Isekai.Simulation.Cards;

namespace Isekai.Data;

/// <summary>Effet « Coup préparé » : frappe au début du prochain tour si la cible est encore à portée.</summary>
[GlobalClass]
public partial class PrepareStrikeEffectResource : CardEffectResource
{
    [Export(PropertyHint.Range, "0,99")]
    public int Amount { get; set; } = 10;

    public override ICardEffect ToEffect() => new PrepareStrikeEffect(Amount);
}
