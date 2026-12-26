using System;
using System.Collections.Generic;

namespace Isekai.Simulation.World;

/// <summary>
/// Combien d'ennemis se jettent dans un combat (§8.1). Dehors, plusieurs bandes peuvent se croiser au même endroit : un débutant
/// n'a pas à les affronter toutes d'un coup. Les autres hésitent, et restent à l'écart.
/// </summary>
public static class Muster
{
    /// <summary>À partir de ce niveau, plus personne n'hésite.</summary>
    public const int BeginnerLevels = 5;

    /// <param name="levels">Niveaux des ennemis, celui qui déclenche le combat en premier.</param>
    /// <param name="heroLevel">Niveau du héros.</param>
    /// <param name="allies">Ceux qui se battent avec lui.</param>
    /// <returns>Combien entrent, dans l'ordre ; toujours au moins un.</returns>
    public static int Size(IReadOnlyList<int> levels, int heroLevel, int allies = 0)
    {
        if (heroLevel >= BeginnerLevels)
        {
            return levels.Count;
        }

        // Mesuré par « --balance=foes » : au-delà, un héros seul perd plus d'une fois sur deux.
        int side = 1 + Math.Max(0, allies);
        int budget = (heroLevel + 2) * side;
        int most = Math.Max(2, heroLevel) * side;
        int count = 0;
        int sum = 0;
        while (count < levels.Count && count < most && (count == 0 || sum + levels[count] <= budget))
        {
            sum += levels[count++];
        }

        return count;
    }
}
