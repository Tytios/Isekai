using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;

namespace Isekai.Simulation.Progression;

/// <summary>
/// Carte de compétence que peut lâcher un type de monstre (§7.1), avec sa chance (0,05 = 5 %).
/// </summary>
public sealed record SkillDrop(string MonsterId, string CardId, float Chance);

/// <summary>
/// Tirage des cartes de compétence rares à la fin d'un combat (§7.1) : « Vous avez acquis la
/// compétence Hurlement ! ».
/// </summary>
/// <remarks>
/// Un tirage par monstre <b>tué</b> (pas enfui) : il faut l'avoir vaincu. Une carte déjà possédée
/// ne retombe pas, et un même combat ne la donne qu'une fois. Pas de butin en cas de défaite.
/// </remarks>
public static class SkillDrops
{
    /// <summary>Tire les cartes obtenues et les ajoute à la collection du héros.</summary>
    /// <returns>Identifiants des nouvelles cartes, dans l'ordre d'obtention.</returns>
    public static IReadOnlyList<string> Roll(CombatSession session, Combatant hero, IEnumerable<SkillDrop> table, HeroProgress progress, IRandom random)
    {
        var gained = new List<string>();
        if (session.Outcome == CombatOutcome.Defeat)
        {
            return gained;
        }

        var drops = new List<SkillDrop>(table);
        foreach (Combatant monster in session.Combatants)
        {
            if (monster.Team == hero.Team || monster.IsAlive)
            {
                continue;
            }

            foreach (SkillDrop drop in drops)
            {
                if (drop.MonsterId != monster.DefinitionId || progress.Collection.Contains(drop.CardId))
                {
                    continue;
                }

                // Tirage sur 10 000 pour garder la précision des très petites chances.
                if (random.Next(0, 10_000) < (int)MathF.Round(Math.Clamp(drop.Chance, 0f, 1f) * 10_000) && progress.TryAddToCollection(drop.CardId))
                {
                    gained.Add(drop.CardId);
                }
            }
        }

        return gained;
    }
}
