using Godot;
using Isekai.Simulation.Cards;

namespace Isekai.Data;

/// <summary>Effet « Relire ses notes » : reprend la dernière attaque jouée.</summary>
[GlobalClass]
public partial class RereadEffectResource : CardEffectResource
{
    public override ICardEffect ToEffect(int level) => new RereadEffect();
}
