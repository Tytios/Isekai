namespace Isekai.Simulation.Cards;

/// <summary>Famille d'une carte : détermine certaines règles (ex. Peur renchérit les attaques).</summary>
public enum CardKind
{
    /// <summary>Attaque : vise un ennemi.</summary>
    Attack,

    /// <summary>Technique : défense, préparation, soutien…</summary>
    Skill,

    /// <summary>Carte de statut imposée par un ennemi (notes de conception §7.3).</summary>
    Status,
}

/// <summary>Ce que vise une carte quand on la joue.</summary>
public enum CardTargeting
{
    /// <summary>Un ennemi à portée (et en vue si la carte l'exige).</summary>
    Enemy,

    /// <summary>Le lanceur lui-même (aucune cible à choisir).</summary>
    Self,
}

/// <summary>Où ajouter une carte imposée à un combattant.</summary>
public enum PileDestination
{
    Hand,
    DrawPile,
    Discard,
}
