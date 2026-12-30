using System.Text.Json.Serialization;

namespace Isekai.Simulation.Combat;

/// <summary>
/// Un geste accompli dans un combat, sous une forme qui voyage : un combat est entièrement décrit par son point de
/// départ et la suite de ses gestes (§12).
/// </summary>
/// <remarks>
/// Les combattants sont désignés par leur identifiant et les cartes par leur rang dans la main : les objets, eux, ne sont
/// pas les mêmes d'un ordinateur à l'autre.
/// </remarks>
/// <param name="Actor">Identifiant de celui qui agit.</param>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "s")]
[JsonDerivedType(typeof(PlaceStep), "place")]
[JsonDerivedType(typeof(StartStep), "start")]
[JsonDerivedType(typeof(MoveStep), "move")]
[JsonDerivedType(typeof(CardStep), "card")]
[JsonDerivedType(typeof(FleeStep), "flee")]
[JsonDerivedType(typeof(EndTurnStep), "end")]
[JsonDerivedType(typeof(ComboStep), "combo")]
[JsonDerivedType(typeof(DefenseStep), "defense")]
[JsonDerivedType(typeof(OrderStep), "order")]
[JsonDerivedType(typeof(SwapStep), "swap")]
[JsonDerivedType(typeof(HandOverStep), "ai")]
[JsonDerivedType(typeof(ToppleStep), "topple")]
[JsonDerivedType(typeof(SpareStep), "spare")]
public abstract record CombatStep(int Actor);

/// <summary>Préparation : il choisit sa case de départ.</summary>
public sealed record PlaceStep(int Actor, int Q, int R) : CombatStep(Actor);

/// <summary>Le combat commence.</summary>
public sealed record StartStep() : CombatStep(-1);

public sealed record MoveStep(int Actor, int Q, int R) : CombatStep(Actor);

/// <summary>Une carte jouée.</summary>
/// <param name="Actor">Celui qui la joue.</param>
/// <param name="Belt">Elle vient de la ceinture, pas de la main.</param>
/// <param name="Index">Son rang.</param>
/// <param name="Target">Identifiant de la cible (<c>null</c> : soi-même).</param>
/// <param name="Press">Dernière attaque du tour : elle peut être appuyée (§7.11 bis).</param>
public sealed record CardStep(int Actor, bool Belt, int Index, int? Target, bool Press = false) : CombatStep(Actor);

public sealed record FleeStep(int Actor) : CombatStep(Actor);

public sealed record EndTurnStep(int Actor) : CombatStep(Actor);

/// <summary>Résultat du geste d'un enchaînement (§7.11).</summary>
public sealed record ComboStep(int Actor, ComboOutcome Outcome) : CombatStep(Actor);

/// <summary>Sa réaction à l'attaque qui arrive (§7.11).</summary>
public sealed record DefenseStep(int Actor, DefenseOutcome Outcome) : CombatStep(Actor);

/// <summary>Consigne aux alliés (§10) ; sans consigne : il retire la précédente.</summary>
public sealed record OrderStep(int Actor, AllyOrderKind? Order, int? Target) : CombatStep(Actor);

/// <summary>Il sort l'arme de son dos.</summary>
public sealed record SwapStep(int Actor) : CombatStep(Actor);

/// <summary>Il renverse le rocher voisin.</summary>
public sealed record ToppleStep(int Actor, int Q, int R) : CombatStep(Actor);

/// <summary>On le laisse partir.</summary>
public sealed record SpareStep(int Actor) : CombatStep(Actor);

/// <summary>Son joueur est parti : son héros finit le combat tout seul.</summary>
public sealed record HandOverStep(int Actor, AiProfile Profile) : CombatStep(Actor);
