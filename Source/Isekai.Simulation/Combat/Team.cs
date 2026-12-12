namespace Isekai.Simulation.Combat;

/// <summary>Camp d'un combattant : deux combattants de camps différents sont ennemis.</summary>
public enum Team
{
    /// <summary>Le ou les héros joueurs.</summary>
    Players,

    Monsters,

    /// <summary>Groupes d'aventuriers non joueurs qui parcourent le monde.</summary>
    Adventurers,

    /// <summary>Monstres d'une autre espèce, dans un combat de territoire entre monstres.</summary>
    Rivals,
}

/// <summary>Issue d'un combat.</summary>
public enum CombatOutcome
{
    Ongoing,

    /// <summary>Tous les ennemis sont morts ou ont fui (sans joueur : un seul camp reste, voir CombatSession.WinningTeam).</summary>
    Victory,

    /// <summary>Tous les joueurs sont tombés.</summary>
    Defeat,

    /// <summary>Le joueur a fui avec succès.</summary>
    Fled,
}
