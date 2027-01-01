using System;
using System.Collections.Generic;
using System.Linq;

namespace Isekai.Simulation.Town;

/// <summary>Ce que vaut un combat pour une épreuve d'ordre.</summary>
public enum TrialVerdict
{
    Passed,

    /// <summary>L'arme de la branche n'a pas servi.</summary>
    OtherWeapon,

    /// <summary>Des adversaires trop faibles pour prouver quoi que ce soit.</summary>
    TooEasy,

    /// <summary>La condition n'a pas été tenue.</summary>
    Broken,
}

/// <summary>
/// Une épreuve pour entrer dans un ordre (chapitre 1) : un combat gagné dans le bon donjon, avec l'arme de sa branche, et
/// d'une certaine façon. La rater ne coûte rien.
/// </summary>
/// <param name="Family">Arme de la branche.</param>
/// <param name="Rule">Façon de se battre.</param>
/// <param name="MinLevels">Somme de niveaux à affronter au moins.</param>
public sealed record OrderTrial(string Family, ClauseDefinition Rule, int MinLevels)
{
    /// <param name="facts">Comment le héros s'est battu.</param>
    /// <param name="families">Types d'arme des cartes qu'il a jouées.</param>
    /// <param name="levels">Niveaux de ceux qu'il a vaincus.</param>
    public TrialVerdict Judge(FightFacts facts, IReadOnlyCollection<string> families, IEnumerable<int> levels)
        => !families.Contains(Family, StringComparer.Ordinal) ? TrialVerdict.OtherWeapon
            : levels.Sum() < MinLevels ? TrialVerdict.TooEasy
            : Rule.Holds(facts) ? TrialVerdict.Passed : TrialVerdict.Broken;
}
