using Godot;
using Isekai.Simulation.Cards;

namespace Isekai.Data;

/// <summary>Effet « Changer de place » avec la cible.</summary>
[GlobalClass]
public partial class TradePlacesEffectResource : CardEffectResource
{
    public override ICardEffect ToEffect(int level) => new TradePlacesEffect();
}
