using Isekai.Simulation.Combat;
using Isekai.Simulation.Hex;

namespace Isekai.Simulation.Cards;

/// <summary>
/// Change le sol autour de la cible (ou du lanceur, sans cible) : feu, glace ou toile. Le terrain
/// décide de ce qui prend : voir <see cref="CombatSession.ChangeGround"/>.
/// </summary>
public sealed record GroundEffect(GroundKind Kind, int Radius = 0) : ICardEffect
{
    public void Apply(CombatSession combat, Combatant source, Combatant? target, CardDefinition card)
    {
        HexCoord center = target?.Position ?? source.Position;
        foreach (HexCoord cell in HexCoord.Range(center, Radius))
        {
            // Un cracheur de feu au contact ne s'immole pas : sa propre case est épargnée.
            if (cell != source.Position)
            {
                combat.ChangeGround(cell, Kind);
            }
        }
    }

    // Un petit plus, jamais une raison suffisante de jouer la carte.
    public int Score(CombatSession combat, Combatant source, Combatant? target)
        => target is not null && Kind == GroundKind.Fire && combat.CanBurn(target.Position) && !target.IsFireproof ? 1 : 0;
}
