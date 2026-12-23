using Isekai.Simulation.Combat;
using Isekai.Simulation.Hex;

namespace Isekai.Simulation.Cards;

/// <summary>
/// Charge : le lanceur fonce en ligne droite vers la cible, puis frappe s'il arrive au contact.
/// Chaque case parcourue ajoute <paramref name="BonusPerCell"/> dégâts (l'élan).
/// </summary>
public sealed record ChargeEffect(int Amount, int BonusPerCell = 1) : ICardEffect
{
    public void Apply(CombatSession combat, Combatant source, Combatant? target, CardDefinition card)
    {
        if (target is null)
        {
            return;
        }

        HexCoord start = source.Position;
        if (combat.Charge(source, target))
        {
            combat.DealDamage(source, target, Amount + BonusPerCell * start.DistanceTo(source.Position), card: card);
        }
    }

    // Une charge qui n'arrive pas au contact ne vaut rien.
    public int Score(CombatSession combat, Combatant source, Combatant? target)
    {
        if (target is null)
        {
            return 0;
        }

        var path = combat.ChargePath(source.Position, target);
        HexCoord end = path.Count > 0 ? path[^1] : source.Position;
        return end.DistanceTo(target.Position) <= 1 ? combat.PreviewDamage(source, target, Amount + BonusPerCell * path.Count) + 2 : 0;
    }
}
