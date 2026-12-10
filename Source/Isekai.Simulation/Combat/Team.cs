namespace Isekai.Simulation.Combat;

/// <summary>Camp d'un combattant.</summary>
public enum Team
{
    Players,
    Monsters,
}

/// <summary>Issue d'un combat.</summary>
public enum CombatOutcome
{
    Ongoing,

    /// <summary>Tous les ennemis sont morts ou ont fui.</summary>
    Victory,

    /// <summary>Tous les joueurs sont tombés.</summary>
    Defeat,

    /// <summary>Le joueur a fui avec succès.</summary>
    Fled,
}
