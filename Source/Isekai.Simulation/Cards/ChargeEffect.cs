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

        return Lands(combat, source.Position, target)
            ? combat.PreviewDamage(source, target, Amount + BonusPerCell * combat.ChargePath(source.Position, target).Count) + 2
            : 0;
    }

    /// <summary>Partie de cette case, la charge arrive-t-elle au contact ?</summary>
    public static bool Lands(CombatSession combat, HexCoord from, Combatant target)
    {
        var path = combat.ChargePath(from, target);
        return (path.Count > 0 ? path[^1] : from).DistanceTo(target.Position) <= 1;
    }
}
