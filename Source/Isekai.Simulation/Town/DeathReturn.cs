using System;
using System.Collections.Generic;

namespace Isekai.Simulation.Town;

/// <summary>Où le héros reprend conscience après une défaite.</summary>
public enum ReturnPlace
{
    /// <summary>Le hameau le plus proche : des passants l'ont ramené, et se sont servis.</summary>
    Hamlet,

    /// <summary>L'auberge : cher, mais on se réveille soigné et reposé.</summary>
    Inn,

    /// <summary>La guilde : gratuit, mais on repart fourbu.</summary>
    Guild,

    /// <summary>Un soigneur d'un groupe voisin l'a relevé sur place.</summary>
    Healer,

    /// <summary>Les trois premiers jours : le rôdeur de Hilda le porte à l'infirmerie, sans qu'on ait à choisir.</summary>
    Ranger,
}

/// <summary>Conditions d'un retour.</summary>
/// <param name="Place">Lieu du réveil.</param>
/// <param name="GoldCost">Couronnes perdues.</param>
/// <param name="HpRatio">Part des PV au réveil.</param>
/// <param name="StaminaRatio">Part de l'endurance au réveil (<c>null</c> : inchangée).</param>
public sealed record ReturnTerms(ReturnPlace Place, int GoldCost, float HpRatio, float? StaminaRatio);

/// <summary>
/// La mort (§13) : l'expérience du combat est toujours perdue ; le reste dépend du lieu choisi. Il
/// y a toujours au moins deux choix, même sans un cuivre. Ce qu'on ne peut pas choisir n'est pas proposé.
/// </summary>
public static class DeathReturn
{
    /// <summary>Part de la bourse perdue au hameau.</summary>
    public const float HamletLoss = 0.25f;

    /// <summary>Distance (en dalles) où un groupe entend le combat.</summary>
    public const int HealerReach = 4;

    /// <summary>Chance (sur 100) que le soigneur choisisse d'aider.</summary>
    public const int HealerChance = 65;

    /// <summary>Le rôdeur est déjà payé : gratuit, mais l'on repart aussi fourbu que de la guilde.</summary>
    public static ReturnTerms Watched { get; } = new(ReturnPlace.Ranger, 0, 0.4f, 0.25f);

    /// <summary>Dédommagement du soigneur : quelques pièces, jamais plus que la bourse.</summary>
    public static int HealerFee(int level, int gold) => Math.Min(gold, 3 + level);

    /// <param name="gold">Couronnes de la bourse.</param>
    /// <param name="level">Niveau du héros.</param>
    /// <param name="innPrice">Prix d'une nuit à l'auberge (<c>null</c> : il n'y en a pas).</param>
    /// <param name="healerHelps">Un soigneur proche a choisi de l'aider.</param>
    public static IReadOnlyList<ReturnTerms> Options(int gold, int level, int? innPrice, bool healerHelps)
    {
        var options = new List<ReturnTerms>();
        if (healerHelps)
        {
            options.Add(new ReturnTerms(ReturnPlace.Healer, HealerFee(level, gold), 0.5f, null));
        }

        options.Add(new ReturnTerms(ReturnPlace.Hamlet, (int)MathF.Floor(gold * HamletLoss), 0.6f, 0.5f));
        if (innPrice * 2 is { } inn && gold >= inn)
        {
            options.Add(new ReturnTerms(ReturnPlace.Inn, inn, 1f, 1f));
        }

        options.Add(new ReturnTerms(ReturnPlace.Guild, 0, 0.4f, 0.25f));
        return options;
    }
}
