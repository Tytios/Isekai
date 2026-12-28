using System;
using System.Collections.Generic;
using System.Linq;

namespace Isekai.Simulation.Progression;

/// <summary>Où en est le héros avec un type d'arme.</summary>
public enum ExpertiseRank
{
    Novice,
    Initiate,
    Seasoned,
    Expert,
    Master,
}

/// <summary>
/// L'expertise dans un type d'arme : le nombre de cartes de ce type que le héros a assez jouées. Plus il en a, plus les
/// gestes en temps réel (parade, esquive, enchaînement) lui laissent de marge arme en main. C'est elle, et non une
/// option, qui rend une parade facile : elle se gagne.
/// </summary>
/// <param name="Family">Le type d'arme (« sword », « bow »…).</param>
/// <param name="ExperiencedCards">Cartes de ce type arrivées au niveau <see cref="ExperiencedLevel"/>.</param>
public readonly record struct WeaponExpertise(string Family, int ExperiencedCards)
{
    /// <summary>Niveau à partir duquel une carte compte comme expérimentée.</summary>
    public const int ExperiencedLevel = 3;

    /// <summary>Marge gagnée par carte expérimentée, et nombre de cartes au-delà duquel on n'apprend plus rien.</summary>
    private const double EasePerCard = 0.09;
    private const int MostCards = 8;

    private static readonly int[] RankCards = { 1, 3, 5, MostCards };

    /// <summary>Ce qui multiplie la durée où l'on a le droit d'appuyer (1 : débutant).</summary>
    public double Ease => 1 + (EasePerCard * Math.Min(ExperiencedCards, MostCards));

    /// <summary>La même chose en pour cent, pour l'affichage.</summary>
    public int Bonus => (int)Math.Round((Ease - 1) * 100);

    public ExpertiseRank Rank
    {
        get
        {
            int cards = ExperiencedCards;
            return (ExpertiseRank)RankCards.Count(needed => cards >= needed);
        }
    }

    /// <summary>L'expertise d'un type d'arme. Une carte qui mêle deux armes compte pour les deux.</summary>
    public static WeaponExpertise Of(string family, HeroProgress progress, Func<string, string> familyOf)
        => new(family, progress.Collection.Count(id => familyOf(id).Split('+').Contains(family) && progress.CardLevel(id) >= ExperiencedLevel));

    /// <summary>L'expertise qui sert avec cet équipement : la meilleure des deux mains.</summary>
    public static WeaponExpertise Of(Loadout held, HeroProgress progress, Func<string, string> familyOf)
        => held.EquippedFamilies.Select(family => Of(family, progress, familyOf)).OrderByDescending(e => e.ExperiencedCards).FirstOrDefault();
}
