using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Cards;

namespace Isekai.Simulation.Combat;

/// <summary>
/// Enchaînement offensif (notes de conception §7.11) : une suite de cartes jouées d'affilée sur la
/// même cible ouvre un QTE qui offre un coup gratuit. Ex. Coup droit puis Revers → « Taille finale ».
/// </summary>
/// <remarks>
/// Côté jeu, construit depuis les ressources <c>Data/Combos/*.tres</c> : l'auteur en crée sans code.
/// </remarks>
public sealed class ComboDefinition
{
    /// <summary>Identifiant stable (sert à la sauvegarde des enchaînements découverts).</summary>
    public required string Id { get; init; }

    public required string Name { get; init; }

    public string Description { get; init; } = string.Empty;

    /// <summary>Identifiants des cartes, dans l'ordre où il faut les jouer.</summary>
    public required IReadOnlyList<string> Sequence { get; init; }

    /// <summary>Dégâts du coup offert, QTE réussi.</summary>
    public int Damage { get; init; }

    /// <summary>Dégâts du coup offert, QTE parfait.</summary>
    public int PerfectDamage { get; init; }

    /// <summary>Enchaînement caché : absent des aperçus tant qu'on ne l'a pas réussi une fois.</summary>
    public bool Hidden { get; init; }

    /// <summary>Carte dont le niveau débloque l'enchaînement (vide : débloqué dès le départ).</summary>
    public string UnlockCardId { get; init; } = string.Empty;

    /// <summary>Niveau requis de <see cref="UnlockCardId"/>.</summary>
    public int UnlockLevel { get; init; }

    /// <summary>Le « coup appuyé » (§7.11 bis) : pas une suite de cartes, mais la dernière attaque du tour qu'on accompagne.</summary>
    public const string PressId = "press";

    public bool IsPress => Id == PressId;

    /// <summary>La carte qu'on appuie : son geste se rejoue.</summary>
    public CardDefinition? Blow { get; init; }

    /// <summary>Ce que rapporte la dernière attaque du tour, appuyée au bon moment (<c>null</c> : cette carte ne frappe pas).</summary>
    public static ComboDefinition? Press(CardDefinition card, CombatRules rules)
    {
        int strength = card.Kind == CardKind.Attack ? card.Effects.OfType<DamageEffect>().Sum(e => e.Amount * e.Hits) : 0;
        return strength <= 0 ? null : new ComboDefinition
        {
            Id = PressId, Name = card.Name, Blow = card, Sequence = new[] { card.Id },
            Damage = (int)MathF.Ceiling(strength * rules.PressShare), PerfectDamage = (int)MathF.Ceiling(strength * rules.PerfectPressShare),
        };
    }

    /// <summary>
    /// Débloqué ? Dès le départ, ou quand la carte requise a le niveau voulu. Une carte requise
    /// qu'on ne possède pas (niveau 0) ne débloque rien : c'est ainsi qu'une branche d'évolution
    /// (§7.2) ouvre ses propres enchaînements.
    /// </summary>
    /// <param name="cardLevel">Niveau d'une carte de la collection du héros (0 : absente).</param>
    public bool IsUnlocked(Func<string, int> cardLevel)
        => string.IsNullOrEmpty(UnlockCardId) || cardLevel(UnlockCardId) >= Math.Max(1, UnlockLevel);

    /// <summary>La suite de cartes <paramref name="chain"/> se termine-t-elle par cet enchaînement ?</summary>
    public bool EndsWith(IReadOnlyList<string> chain)
    {
        if (Sequence.Count == 0 || chain.Count < Sequence.Count)
        {
            return false;
        }

        int offset = chain.Count - Sequence.Count;
        for (int i = 0; i < Sequence.Count; i++)
        {
            if (!string.Equals(chain[offset + i], Sequence[i], StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// L'enchaînement le plus long que termine <paramref name="chain"/> (le plus long gagne : une
    /// suite de trois cartes l'emporte sur celle de deux qu'elle contient).
    /// </summary>
    public static ComboDefinition? Match(IEnumerable<ComboDefinition> combos, IReadOnlyList<string> chain)
        => combos.Where(c => c.EndsWith(chain)).OrderByDescending(c => c.Sequence.Count).FirstOrDefault();

    public override string ToString() => Name;
}

/// <summary>Résultat du QTE d'un enchaînement.</summary>
public enum ComboOutcome
{
    /// <summary>Raté : seul le bonus est perdu, jamais l'action déjà jouée.</summary>
    Missed,

    /// <summary>Réussi : le coup offert part.</summary>
    Hit,

    /// <summary>Parfait : le coup offert part, plus fort.</summary>
    Perfect,
}

/// <summary>Enchaînement en attente de son QTE.</summary>
/// <param name="Combo">L'enchaînement déclenché.</param>
/// <param name="Target">La cible des cartes de la suite, qui recevra le coup offert.</param>
public sealed record PendingCombo(ComboDefinition Combo, Combatant Target);

/// <summary>Le QTE d'enchaînement se note comme une parade : même fenêtre, mêmes réglages.</summary>
public static class ComboTiming
{
    /// <summary>Résultat du QTE, d'après l'écart d'appui (<c>null</c> : pas d'appui).</summary>
    public static ComboOutcome Grade(double? offset, DefenseTuning tuning)
        => DefenseTiming.Grade(offset, tuning) switch
        {
            DefenseOutcome.Perfect => ComboOutcome.Perfect,
            DefenseOutcome.Parried => ComboOutcome.Hit,
            _ => ComboOutcome.Missed,
        };
}
