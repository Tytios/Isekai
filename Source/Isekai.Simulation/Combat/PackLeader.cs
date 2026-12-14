using System.Collections.Generic;
using System.Linq;

namespace Isekai.Simulation.Combat;

/// <summary>Désignation du chef d'une meute au moment où le combat éclate (notes de conception §9).</summary>
public static class PackLeader
{
    /// <summary>
    /// Indice du chef parmi les monstres d'un combat, ou <c>null</c> s'il n'y a pas de meute :
    /// il faut au moins deux monstres de la même espèce qui chassent en meute. Le chef est le
    /// plus haut niveau, puis le plus robuste, puis le premier arrivé.
    /// </summary>
    /// <param name="monsters">Espèce, niveau, PV max et chasse en meute de chaque monstre, dans l'ordre d'arrivée.</param>
    public static int? Pick(IReadOnlyList<(string Species, int Level, int MaxHp, bool PackTactics)> monsters)
    {
        var pack = monsters
            .Select((m, index) => (m, index))
            .Where(x => x.m.PackTactics)
            .GroupBy(x => x.m.Species)
            .Where(g => g.Count() >= 2)
            .OrderByDescending(g => g.Count())
            .FirstOrDefault();

        return pack?
            .OrderByDescending(x => x.m.Level)
            .ThenByDescending(x => x.m.MaxHp)
            .ThenBy(x => x.index)
            .First().index;
    }
}
