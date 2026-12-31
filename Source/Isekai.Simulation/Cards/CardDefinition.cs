using System;
using System.Collections.Generic;
using System.Linq;

namespace Isekai.Simulation.Cards;

/// <summary>
/// Description d'une carte (ses règles), commune à tous ses exemplaires.
/// </summary>
/// <remarks>
/// <para>
/// Une carte est une <b>composition d'effets</b> réutilisables (<see cref="ICardEffect"/>) plutôt
/// qu'une classe par carte : ajouter une carte ne demande aucun code dans le cas courant.
/// Côté jeu, ces définitions sont construites à partir des ressources <c>.tres</c> de <c>Data/</c>.
/// </para>
/// <para>
/// Les propriétés <c>InHand…</c> décrivent l'effet passif d'une carte de statut tant qu'elle
/// encombre la main (ex. Crachat : déplacement 2× plus cher).
/// </para>
/// </remarks>
public sealed class CardDefinition
{
    /// <summary>Identifiant stable (sert aux sauvegardes et à l'XP de carte).</summary>
    public required string Id { get; init; }

    public required string Name { get; init; }

    /// <summary>Carte dont celle-ci est une version (vide : elle-même). Les enchaînements ne font pas la différence.</summary>
    public string Origin { get; init; } = string.Empty;

    /// <summary>Le geste reconnu par les enchaînements : celui de la carte d'origine.</summary>
    public string Gesture => Origin.Length > 0 ? Origin : Id;

    /// <summary>Niveau de la carte (§7.2) : ses effets sont déjà calculés pour ce niveau.</summary>
    public int Level { get; init; } = 1;

    public string Description { get; init; } = string.Empty;

    public CardKind Kind { get; init; } = CardKind.Attack;

    public CardTargeting Targeting { get; init; } = CardTargeting.Enemy;

    /// <summary>Coût en Points de Décision.</summary>
    public int Cost { get; init; }

    /// <summary>Portée minimale, en cases (1 = au contact).</summary>
    public int MinRange { get; init; } = 1;

    /// <summary>Portée maximale, en cases.</summary>
    public int MaxRange { get; init; } = 1;

    /// <summary>La cible doit-elle être visible (pas d'arbre entre les deux) ?</summary>
    public bool RequiresLineOfSight { get; init; } = true;

    /// <summary>Jouer cette carte termine le tour (ex. Coup préparé, notes §7.4).</summary>
    public bool EndsTurn { get; init; }

    /// <summary>Une fois jouée, la carte quitte le combat au lieu d'aller à la défausse.</summary>
    public bool ExhaustOnPlay { get; init; }

    /// <summary>Un cri qui effraie de loin, sans blesser (hurlement, rugissement).</summary>
    public bool IsCry => Kind == CardKind.Skill && Targeting == CardTargeting.Enemy && MaxRange > 1 && Effects.Count > 0 && Effects.All(e => e is AddStatusCardEffect);

    /// <summary>Une garde : une carte sur soi qui encaisse. Elle seule permet de parer les coups qui arrivent (§7.11).</summary>
    public bool IsGuard => Targeting == CardTargeting.Self && Effects.Any(e => e is BlockEffect);

    /// <summary>
    /// Posture de l'arme (garde ou coup préparé) : elle ne vient pas de la pioche, on la choisit à chaque tour avec les PD
    /// qu'il reste (§7.11 bis). Voir <see cref="CardPiles.Stances"/>.
    /// </summary>
    public bool IsStance { get; init; }

    /// <summary>Magie : portée par la puissance magique (bâton, grimoire), pas par la lame qu'on tient.</summary>
    public bool IsMagic { get; init; }

    /// <summary>Mana demandé à un lanceur dont on compte le mana (le héros).</summary>
    public int ManaCost { get; init; }

    /// <summary>Chance de coup critique en plus, sur 100 (coup dans le dos…).</summary>
    public int CritBonus { get; init; }

    /// <summary>Écart de ses dégâts autour de la moyenne, en pour cent (voir <see cref="DamageSpread"/> ; 0 : toujours pareil).</summary>
    public int Spread { get; init; }

    /// <summary>Effets appliqués, dans l'ordre, quand la carte est jouée.</summary>
    public IReadOnlyList<ICardEffect> Effects { get; init; } = Array.Empty<ICardEffect>();

    /// <summary>Le trait gravé dans la carte, s'il y en a un (ses effets sont déjà dans <see cref="Effects"/>).</summary>
    public CardTrait? Trait { get; init; }

    /// <summary>
    /// Carte « morte » : son arme n'est plus portée (§7.1). Elle encombre la main sans pouvoir
    /// être jouée, jusqu'à la prochaine composition du deck en lieu sûr.
    /// </summary>
    public bool IsDead { get; init; }

    /// <summary>
    /// Objet du sac que consomme cette carte (<c>null</c> : carte du deck). Elle vient de la
    /// ceinture : hors du deck et de la main, elle ne prend la place d'aucune autre.
    /// </summary>
    public string? ItemId { get; init; }

    /// <summary>Tant que la carte est en main : multiplicateur du coût des déplacements.</summary>
    public int InHandMoveCostMultiplier { get; init; } = 1;

    /// <summary>Tant que la carte est en main : PD en plus pour chaque carte d'attaque.</summary>
    public int InHandAttackCostBonus { get; init; }

    /// <summary>Tant que la carte est en main : PV perdus au début de chaque tour.</summary>
    public int InHandDamagePerTurn { get; init; }

    public override string ToString() => Name;
}
