namespace Isekai.Simulation.Progression;

/// <summary>
/// Progression d'une carte pour un joueur : son XP et son niveau. Liée au type de carte, pas à
/// l'objet (§7.1 : l'XP de Coup droit est conservée quand on change d'épée).
/// </summary>
public sealed class CardProgress
{
    public CardProgress(string cardId) => CardId = cardId;

    public string CardId { get; }

    /// <summary>XP cumulée depuis l'obtention de la carte.</summary>
    public int Xp { get; internal set; }

    public int Level { get; internal set; } = 1;

    /// <summary>Nombre d'utilisations (servira aux branches débloquées par l'usage, §7.2).</summary>
    public int Uses { get; internal set; }

    /// <summary>Utilisations depuis une hauteur, sur une cible en contrebas (Estoc plongeant, §7.2).</summary>
    public int HighUses { get; internal set; }

    /// <summary>Trait gravé par la capitale (<c>null</c> : aucun). Un seul par carte, et pour toujours.</summary>
    public string? Trait { get; internal set; }
}
