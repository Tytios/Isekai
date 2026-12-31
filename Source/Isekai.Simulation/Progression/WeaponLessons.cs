using System;
using System.Collections.Generic;
using System.Linq;

namespace Isekai.Simulation.Progression;

/// <summary>
/// Les cartes d'une arme viennent une par une (demande de l'auteur du 30/12/2026) : de quoi frapper en la prenant, le reste
/// en s'en servant. Sa garde et son coup préparé ne s'apprennent pas : on les a toujours, avec l'arme (31/12/2026).
/// </summary>
/// <remarks>
/// Rien à sauvegarder en plus : l'habitude est la somme des cartes de ce type déjà jouées. On n'en apprend qu'une par
/// combat, pour avoir le temps de l'essayer.
/// </remarks>
public static class WeaponLessons
{
    /// <summary>Cartes de ce type déjà jouées qu'il faut pour la deuxième carte, la troisième…</summary>
    private static readonly int[] Steps = { 6, 15, 26, 40, 56 };

    /// <summary>Ce qu'on sait jouer d'emblée : la première attaque (à défaut, la première carte).</summary>
    public static IReadOnlyList<string> Basics(IReadOnlyList<string> cards, Func<string, bool> isAttack)
        => cards.Where(isAttack).Concat(cards).Take(1).ToList();

    /// <summary>La prochaine carte à apprendre, si l'habitude est prise ; sinon <c>null</c>.</summary>
    /// <param name="cards">Les cartes de l'arme, dans l'ordre où elles s'apprennent.</param>
    /// <param name="knows">Cette carte, ou une de ses évolutions, est déjà connue.</param>
    /// <param name="played">Cartes de ce type d'arme déjà jouées.</param>
    public static string? Next(IReadOnlyList<string> cards, Func<string, bool> knows, int played)
    {
        int known = cards.Count(knows);
        return known < cards.Count && played >= PlaysFor(known) ? cards.First(c => !knows(c)) : null;
    }

    /// <summary>Cartes à jouer pour en apprendre une de plus quand on en connaît déjà <paramref name="known"/>.</summary>
    public static int PlaysFor(int known) => known < 1 ? 0 : Steps[Math.Min(known - 1, Steps.Length - 1)];
}
