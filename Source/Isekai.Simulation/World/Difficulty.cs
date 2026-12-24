namespace Isekai.Simulation.World;

/// <summary>Difficulté choisie par le joueur. À plusieurs, celle de l'hôte vaut pour tous.</summary>
public enum Difficulty
{
    /// <summary>On est là pour l'histoire.</summary>
    Gentle,
    Normal,

    /// <summary>Le monde ne fait pas de cadeau.</summary>
    Harsh,
}

/// <summary>Ce que change la difficulté, en un seul endroit.</summary>
public static class DifficultyRules
{
    /// <summary>Dégâts ajoutés (ou retirés) à chaque coup des monstres.</summary>
    public static int MonsterPower(this Difficulty difficulty) => difficulty switch { Difficulty.Gentle => -1, Difficulty.Harsh => 1, _ => 0 };

    /// <summary>Score à battre avec deux dés, avant tout le reste.</summary>
    public static int CheckTarget(this Difficulty difficulty) => difficulty switch { Difficulty.Gentle => 6, Difficulty.Harsh => 8, _ => 7 };

    /// <summary>
    /// Niveaux qu'un alpha a de plus que le héros. Pas davantage en « rude » : ses coups y sont déjà plus
    /// forts, et un niveau de plus rendait le combat ingagnable (mesuré par « --balance=alpha »).
    /// </summary>
    public static int AlphaLead(this Difficulty difficulty) => difficulty switch { Difficulty.Gentle => 0, _ => 1 };
}
