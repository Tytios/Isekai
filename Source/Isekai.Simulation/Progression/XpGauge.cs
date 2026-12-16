using System;
using System.Collections.Generic;

namespace Isekai.Simulation.Progression;

/// <summary>Morceau de jauge à animer : remplissage de <see cref="From"/> à <see cref="To"/> (0 à 1) au niveau <see cref="Level"/>.</summary>
/// <param name="Level">Niveau affiché pendant ce morceau.</param>
/// <param name="From">Remplissage de départ.</param>
/// <param name="To">Remplissage d'arrivée.</param>
/// <param name="LevelUp">La jauge se remplit jusqu'au bout et le niveau monte à la fin du morceau.</param>
public readonly record struct XpSegment(int Level, float From, float To, bool LevelUp);

/// <summary>
/// Jauge d'XP (notes de conception §7.12) : l'XP est cumulée, mais la jauge montre la progression
/// à l'intérieur du niveau actuel, entre le palier atteint et le suivant.
/// </summary>
public static class XpGauge
{
    /// <summary>Remplissage (0 à 1) de la jauge pour une XP cumulée ; plein au niveau maximal.</summary>
    public static float Fill(int xp, IReadOnlyList<int> thresholds)
    {
        int level = ProgressionRules.LevelFor(xp, thresholds);
        return FillAt(level, xp, thresholds);
    }

    /// <summary>
    /// Étapes de l'animation d'un gain d'XP : une par niveau traversé. Exemple : de 80/100 à
    /// 130 (palier suivant 250) donne 0,8→1 au niveau 1 (montée), puis 0→0,2 au niveau 2.
    /// </summary>
    public static IReadOnlyList<XpSegment> Segments(int xpBefore, int xpAfter, IReadOnlyList<int> thresholds)
    {
        var segments = new List<XpSegment>();
        int level = ProgressionRules.LevelFor(xpBefore, thresholds);
        float from = FillAt(level, xpBefore, thresholds);
        int target = ProgressionRules.LevelFor(Math.Max(xpBefore, xpAfter), thresholds);
        while (level < target)
        {
            segments.Add(new XpSegment(level, from, 1f, LevelUp: true));
            level++;
            from = 0f;
        }

        segments.Add(new XpSegment(level, from, FillAt(level, Math.Max(xpBefore, xpAfter), thresholds), LevelUp: false));
        return segments;
    }

    private static float FillAt(int level, int xp, IReadOnlyList<int> thresholds)
    {
        if (ProgressionRules.NextThreshold(level, thresholds) is not { } next)
        {
            return 1f;
        }

        int previous = level >= 2 ? thresholds[level - 2] : 0;
        return next <= previous ? 1f : Math.Clamp((xp - previous) / (float)(next - previous), 0f, 1f);
    }
}
