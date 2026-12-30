using System.Collections.Generic;
using System.Linq;

namespace Isekai.Simulation.Combat;

// Un groupe qui n'est pas au héros a son propre meneur. Le héros voit ce qu'il décide, et en fait ce qu'il veut.
public sealed partial class CombatSession
{
    private int _ledRound;

    /// <summary>Le meneur des compagnons qui ne sont pas aux ordres du héros (<c>null</c> : personne).</summary>
    public Combatant? Captain => _combatants.FirstOrDefault(c => c.IsActive && c.FollowsCaptain);

    /// <summary>Ce que le meneur a décidé pour ce tour.</summary>
    public AllyOrder? CaptainOrder { get; private set; }

    /// <summary>Au premier des siens qui joue dans un tour, le meneur regarde le terrain et tranche.</summary>
    private void Lead(Combatant next)
    {
        if (IsPreview || next.Team != Team.Players || _ledRound == Round)
        {
            return;
        }

        _ledRound = Round;
        if (Captain is not { } captain || !EnemiesOf(captain).Any())
        {
            CaptainOrder = null;
            return;
        }

        CaptainOrder = Decide(captain);
        Events.Publish(new AllyOrderGivenEvent(captain, CaptainOrder));
    }

    /// <summary>
    /// Couvrir celui qui va tomber, reculer quand tout le monde est à bout, et sinon s'acharner sur le même : le chef, celui
    /// qui tire ou soigne de loin, le plus entamé. Sans hasard : les deux ordinateurs d'une partie à deux décident pareil.
    /// </summary>
    private AllyOrder Decide(Combatant captain)
    {
        List<Combatant> mates = _combatants.Where(c => c.IsActive && c.Team == captain.Team).ToList();
        List<Combatant> foes = EnemiesOf(captain).ToList();
        if (mates.Sum(m => m.Hp) * 10 < mates.Sum(m => m.MaxHp) * 3 && foes.Count >= mates.Count)
        {
            return new AllyOrder(AllyOrderKind.FallBack, captain);
        }

        Combatant weakest = mates.OrderBy(m => (float)m.Hp / m.MaxHp).ThenBy(m => m.Id).First();
        if (mates.Count > 1 && weakest.Hp * 3 < weakest.MaxHp && foes.Any(f => f.Position.DistanceTo(weakest.Position) <= 2))
        {
            return new AllyOrder(AllyOrderKind.Protect, weakest);
        }

        Combatant? before = CaptainOrder?.Target;
        Combatant marked = foes
            .OrderBy(f => f.Hp + (3 * mates.Sum(m => m.Position.DistanceTo(f.Position)) / mates.Count) - (f.IsLeader ? 8 : 0) - (f.Ai is { KeepsDistance: true } ? 5 : 0) - (f == before ? 6 : 0))
            .ThenBy(f => f.Id)
            .First();
        return new AllyOrder(AllyOrderKind.Focus, captain, marked);
    }
}
