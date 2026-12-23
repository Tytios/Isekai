using System.Collections.Generic;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Hex;

namespace Isekai.Simulation.Combat;

// Catalogue des événements du combat, publiés sur le bus de la CombatSession.
// Exception assumée à « une classe par fichier » : de simples messages de données.
// L'affichage les met en file d'attente et les anime un par un.

/// <summary>Le tour d'un combattant commence.</summary>
public readonly record struct TurnStartedEvent(Combatant Combatant, int Round);

/// <summary>Un combattant s'est déplacé le long du chemin (sans la case de départ).</summary>
public readonly record struct CombatantMovedEvent(Combatant Combatant, IReadOnlyList<HexCoord> Path, int Cost);

/// <summary>Une carte vient d'être jouée.</summary>
public readonly record struct CardPlayedEvent(Combatant Source, CardDefinition Card, Combatant? Target);

/// <summary>Des dégâts ont été infligés.</summary>
public readonly record struct DamageDealtEvent(Combatant Source, Combatant Target, int Damage, int Blocked, bool Critical = false);

/// <summary>Un combattant a gagné de la parade.</summary>
public readonly record struct BlockGainedEvent(Combatant Combatant, int Amount);

/// <summary>Un coup est en préparation (visible de tous).</summary>
public readonly record struct StrikePreparedEvent(Combatant Source, Combatant Target, CardDefinition Card);

/// <summary>Un coup préparé part (ou échoue si la cible s'est éloignée).</summary>
public readonly record struct PreparedStrikeResolvedEvent(Combatant Source, Combatant Target, CardDefinition Card, bool Hit);

/// <summary>Une carte de statut a été imposée à un combattant.</summary>
public readonly record struct StatusCardAddedEvent(Combatant Target, CardDefinition Card, PileDestination Destination);

/// <summary>Un statut en main a fait perdre des PV (ex. Venin).</summary>
public readonly record struct StatusDamageEvent(Combatant Combatant, CardDefinition Card, int Damage);

/// <summary>Un combattant tombe.</summary>
public readonly record struct CombatantDiedEvent(Combatant Combatant);

/// <summary>Un combattant déclare sa fuite depuis une case de sortie.</summary>
public readonly record struct FleeAttemptedEvent(Combatant Combatant);

/// <summary>Le fuyard a été touché : la fuite échoue.</summary>
public readonly record struct FleeFailedEvent(Combatant Combatant);

/// <summary>Le fuyard quitte le combat.</summary>
public readonly record struct CombatantFledEvent(Combatant Combatant);

/// <summary>Le combat est terminé.</summary>
public readonly record struct CombatEndedEvent(CombatOutcome Outcome);

/// <summary>Le moral d'un combattant a changé pendant le combat (allié tombé, chef abattu, PV bas…).</summary>
/// <param name="Combatant">Le combattant concerné.</param>
/// <param name="Change">Variation (négative : il vacille).</param>
/// <param name="Morale">Moral obtenu, plafonné.</param>
public readonly record struct MoraleChangedEvent(Combatant Combatant, float Change, float Morale);

/// <summary>Une réaction défensive en temps réel a joué (§7.11) : <paramref name="Prevented"/> dégâts évités.</summary>
public readonly record struct DefenseResolvedEvent(Combatant Defender, Combatant Attacker, DefenseOutcome Outcome, int Prevented);

/// <summary>Une suite de cartes vient de déclencher un enchaînement (§7.11) : son QTE va s'ouvrir.</summary>
public readonly record struct ComboTriggeredEvent(Combatant Source, Combatant Target, ComboDefinition Combo);

/// <summary>Le QTE d'un enchaînement est joué ; le coup offert suit (sauf raté).</summary>
public readonly record struct ComboResolvedEvent(Combatant Source, Combatant Target, ComboDefinition Combo, ComboOutcome Outcome);

/// <summary>Un combattant a repris des PV (potion, bandage) ; <paramref name="Amount"/> peut être nul.</summary>
public sealed record HealedEvent(Combatant Combatant, int Amount);

/// <summary>Un remède a retiré des cartes de statut.</summary>
public sealed record StatusCuredEvent(Combatant Combatant, int Count);

/// <summary>Une arme vient d'être aiguisée pour le reste du combat.</summary>
public sealed record WeaponSharpenedEvent(Combatant Combatant, int Edge);
