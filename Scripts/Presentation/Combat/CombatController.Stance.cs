using System.Collections.Generic;
using System.Linq;
using Isekai.Presentation.World;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Combat;

namespace Isekai.Presentation.Combat;

/// <summary>
/// Ce que le corps annonce. Une parade ne se joue pas dans le vide : on se met en garde, et le geste part quand un coup
/// arrive. Un coup préparé se voit davantage encore : l'arme est déjà levée, et cette posture-là passe avant la garde
/// (demande de l'auteur, 30/12/2026).
/// </summary>
public partial class CombatController
{
    private const string GuardStance = "Melee_Blocking";
    private const string CaughtBlow = "Melee_Block_Hit";

    /// <summary>Ceux dont l'arme est levée, prête à partir.</summary>
    private readonly HashSet<Combatant> _poised = new();

    private readonly HashSet<Combatant> _offHand = new();

    private static bool OnlyGuards(CardDefinition card) => card.IsGuard;

    private void RaiseGuard(Combatant who)
    {
        if (!_poised.Contains(who) && _views[who].CanPlay(GuardStance))
        {
            _views[who].Posture = GuardStance;
        }
    }

    private void RaiseWeapon(Combatant who, CardDefinition card)
    {
        string stance = AnimationOf(card, delayed: true) switch
        {
            var s when s.StartsWith("Ranged_Bow", System.StringComparison.Ordinal) => "Ranged_Bow_Aiming_Idle",
            var s when s.EndsWith("2H_Attack_Stab", System.StringComparison.Ordinal) => "Ready_Thrust",
            var s when s.Contains("_2H_", System.StringComparison.Ordinal) => "Ready_Heavy",
            var s when s.StartsWith("Melee_", System.StringComparison.Ordinal) => "Ready_Strike",
            var s when s.StartsWith("Punch", System.StringComparison.Ordinal) => "Ready_Strike",
            _ => string.Empty,
        };
        if (_views[who].CanPlay(stance))
        {
            _poised.Add(who);
            _views[who].Posture = stance;
        }
    }

    /// <summary>Retour à la garde ordinaire. Un coup préparé tient tant qu'il n'est pas parti.</summary>
    private void Relax(Combatant who, bool strikeGone = false)
    {
        if (strikeGone)
        {
            _poised.Remove(who);
        }

        if (!_poised.Contains(who))
        {
            _views[who].Posture = null;
        }
    }

    /// <summary>
    /// Le combat est fini : plus personne ne garde l'arme levée. Le héros reprend la même silhouette dans le monde : sans cela,
    /// un coup préparé jamais parti le laissait figé, le bras en l'air.
    /// </summary>
    private void StandDown()
    {
        _poised.Clear();
        foreach (UnitView view in _views.Values)
        {
            view.Posture = null;
        }

        _chantRing?.QueueFree();
        _chantRing = null;
    }

    /// <summary>Une arme dans chaque main : les coups partent à tour de rôle, et le second croise les lames.</summary>
    private string StrikeAnimation(Combatant source, CardDefinition card)
    {
        string animation = AnimationOf(card, delayed: false);
        if (!source.HasTwoBlades || !animation.StartsWith("Melee_1H_Attack", System.StringComparison.Ordinal) || _offHand.Add(source))
        {
            return animation;
        }

        _offHand.Remove(source);
        return animation.Contains("Stab", System.StringComparison.Ordinal) ? "Melee_Dualwield_Attack_Stab"
            : animation.Contains("Chop", System.StringComparison.Ordinal) ? "Melee_Dualwield_Attack_Chop" : "Melee_Dualwield_Attack_Slice";
    }
}
