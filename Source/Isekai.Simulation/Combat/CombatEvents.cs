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
public readonly record struct CombatantMovedEvent(Combatant Combatant, IReadOnlyList<HexCoord> Path, HexCoord From = default);

/// <summary>Une carte vient d'être jouée.</summary>
public readonly record struct CardPlayedEvent(Combatant Source, CardDefinition Card, Combatant? Target);

/// <summary>Des dégâts ont été infligés.</summary>
public readonly record struct DamageDealtEvent(Combatant Source, Combatant Target, int Damage, int Blocked, bool Critical = false);

/// <summary>Un combattant a gagné de la parade.</summary>
public readonly record struct BlockGainedEvent(Combatant Combatant, int Amount);

/// <summary>Un coup est en préparation (visible de tous).</summary>
public readonly record struct StrikePreparedEvent(Combatant Source, Combatant Target, CardDefinition Card);

/// <summary>Un coup entièrement arrêté se paie : la garde rend ce qu'elle a à rendre.</summary>
public readonly record struct RiposteEvent(Combatant Source, Combatant Target);

/// <summary>Une arme se met en attente du premier venu.</summary>
public readonly record struct BraceRaisedEvent(Combatant Source, CardDefinition Card);

/// <summary>Quelqu'un a marché sur une lance en arrêt : il est stoppé net, les dégâts suivent.</summary>
public readonly record struct BraceStruckEvent(Combatant Source, Combatant Target, CardDefinition Card);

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

/// <summary>Le défenseur a esquivé : la carte n'a eu aucun effet, et il est maintenant en <paramref name="Cell"/>.</summary>
public readonly record struct DodgedEvent(Combatant Defender, Combatant Attacker, HexCoord Cell);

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

/// <summary>Ce qui a blessé, dans le décor.</summary>
public enum TerrainHarm
{
    Shock,
    Fall,
    Fire,

    /// <summary>Le prix d'une boucle qui donne un PD de plus.</summary>
    Pact,

    /// <summary>Il s'est blessé sur ce qu'il frappait.</summary>
    Thorns,

    /// <summary>Le courant qui court dans l'eau.</summary>
    Current,

    /// <summary>Un rocher renversé.</summary>
    Boulder,
}

/// <summary>Le courant court dans l'eau depuis <paramref name="From"/> et touche tous ceux-là.</summary>
public readonly record struct CurrentRanEvent(HexCoord From, IReadOnlyList<Combatant> Struck);

/// <summary>Un arbre s'abat sur ces cases.</summary>
public readonly record struct TreeFelledEvent(Combatant Source, HexCoord Tree, IReadOnlyList<HexCoord> Path);

/// <summary>Un rocher vient d'être renversé et roule.</summary>
public readonly record struct RockToppledEvent(Combatant Source, HexCoord Rock, IReadOnlyList<HexCoord> Path, Combatant? Struck, bool Sinks);

/// <summary>Le décor a fait perdre des PV (choc, chute, feu).</summary>
public sealed record TerrainDamageEvent(Combatant Combatant, TerrainHarm Cause, int Damage);

/// <summary>Un combattant a été repoussé (chemin vide : il n'a pas reculé).</summary>
public sealed record CombatantPushedEvent(Combatant Source, Combatant Target, IReadOnlyList<HexCoord> Path, PushEnd End, Combatant? Struck);

/// <summary>Poussé à l'eau, il aura moins de PD à son prochain tour.</summary>
public sealed record CombatantSoakedEvent(Combatant Combatant, int LostPoints);

/// <summary>Le sol d'une case a changé (<see cref="GroundKind.None"/> : redevenu ordinaire).</summary>
public sealed record GroundChangedEvent(HexCoord Cell, GroundKind Kind);

/// <summary>Le héros a donné une consigne à ses alliés, ou l'a retirée.</summary>
public sealed record AllyOrderGivenEvent(Combatant Leader, AllyOrder? Order);

/// <summary>Un allié s'est interposé.</summary>
public sealed record AllyGuardedEvent(Combatant Guard, Combatant Protected);

/// <summary>Ils ont échangé leurs places (les positions sont déjà les nouvelles).</summary>
public sealed record PlacesTradedEvent(Combatant Source, Combatant Target);

/// <summary>On lui a pris des PD pour son prochain tour.</summary>
public sealed record PointsRobbedEvent(Combatant Target, int Points);

/// <summary>Il a gagné des pas pour ce tour.</summary>
public sealed record QuickenedEvent(Combatant Combatant, int Steps);

/// <summary>La cible était prise en tenaille : le coup porte plus fort.</summary>
public sealed record PincerEvent(Combatant Source, Combatant Target);

/// <summary>Il est tombé sans avoir lancé ce qu'il avait ramassé : la chose est de nouveau par terre.</summary>
public sealed record LitterDroppedEvent(Combatant Combatant, HexCoord Cell, CardDefinition Card);

/// <summary>Il a ramassé ce qui traînait sur cette case.</summary>
public sealed record LitterPickedUpEvent(Combatant Combatant, HexCoord Cell, CardDefinition Card);

/// <summary>Il a sorti l'arme de son dos.</summary>
public sealed record WeaponSwappedEvent(Combatant Combatant);

/// <summary>Une carte est partie dans le vide : sa cible était déjà tombée.</summary>
public sealed record CardWastedEvent(Combatant Source, CardDefinition Card, Combatant Target);
