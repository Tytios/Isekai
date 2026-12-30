using System.Collections.Generic;

namespace Isekai.Simulation.Combat;

/// <summary>
/// Le tour de deux héros qui composent en même temps (§12) : leurs actions se jouent en alternance, dans l'ordre d'initiative.
/// </summary>
public static class DuoTurn
{
    /// <summary>
    /// Répète les deux files sur une copie, telles qu'elles se joueront : les actions qui ne passeraient pas (case prise par
    /// l'autre, cible déjà tombée).
    /// </summary>
    public static IReadOnlyList<PlannedAction> Clashes(CombatSession session, TurnPlanner first, TurnPlanner second)
    {
        var clashes = new List<PlannedAction>();
        CombatSession trial = session.CreatePreview();
        for (int i = 0; i < System.Math.Max(first.Actions.Count, second.Actions.Count) && !trial.IsOver; i++)
        {
            foreach (TurnPlanner plan in new[] { first, second })
            {
                if (i < plan.Actions.Count && !trial.IsOver && (plan.IsWasted(trial, plan.Actions[i]) || !plan.TryOn(trial, plan.Actions[i])))
                {
                    clashes.Add(plan.Actions[i]);
                }
            }
        }

        return clashes;
    }
}
