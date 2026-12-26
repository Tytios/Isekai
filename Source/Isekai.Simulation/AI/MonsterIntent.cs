using Isekai.Simulation.Cards;
using Isekai.Simulation.Combat;

namespace Isekai.Simulation.AI;

/// <summary>Ce qu'un monstre s'apprête à faire, tel que l'interface l'annonce au joueur.</summary>
public enum MonsterIntentKind
{
    /// <summary>Il frappera avec <see cref="MonsterIntent.Card"/>.</summary>
    Attack,

    /// <summary>Il imposera une carte de statut.</summary>
    Debuff,

    /// <summary>Il jouera une autre carte (parade…).</summary>
    Skill,

    /// <summary>Un coup préparé partira au début de son tour.</summary>
    Prepared,

    /// <summary>Il sortira de la portée d'un coup préparé qui le vise.</summary>
    Dodge,

    /// <summary>Il cherchera à fuir le combat.</summary>
    Flee,

    /// <summary>Il officie : son rituel avance si rien ne le blesse.</summary>
    Chant,

    /// <summary>Un grand coup annoncé au sol tombera au début de son tour.</summary>
    GreatBlow,

    /// <summary>Aucune carte utile : il se rapprochera.</summary>
    Approach,
}

/// <summary>
/// Intention d'un monstre (voir <see cref="MonsterBrain.Intent"/>). <see cref="Card"/> est la
/// carte annoncée, <see cref="Target"/> la cible visée si elle est déjà connue.
/// </summary>
public sealed record MonsterIntent(MonsterIntentKind Kind, CardDefinition? Card = null, Combatant? Target = null);
