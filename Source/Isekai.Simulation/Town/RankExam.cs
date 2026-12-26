namespace Isekai.Simulation.Town;

/// <summary>Ce que la guilde demande à qui veut changer de rang.</summary>
public enum ExamKind
{
    /// <summary>Un combat loyal contre un examinateur, sans mort.</summary>
    Duel,

    /// <summary>Une bête désignée, à abattre sans aide.</summary>
    LoneHunt,

    /// <summary>Un donjon, seul, jusqu'au maître des lieux.</summary>
    Depths,
}

/// <summary>Une épreuve commencée, telle qu'on la retrouve en reprenant la partie.</summary>
/// <param name="Rank">Rang visé.</param>
/// <param name="Q">Où attend la bête (chasse seul).</param>
/// <param name="R">Où attend la bête (chasse seul).</param>
/// <param name="Passed">Réussie : il ne reste qu'à faire tamponner sa carte.</param>
public sealed record ExamSave(AdventurerRank Rank, int Q = 0, int R = 0, bool Passed = false);
