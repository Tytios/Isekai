namespace Isekai.Simulation.World;

/// <summary>Ce que le héros peut faire du combat des autres, tel que l'icône le montre.</summary>
public enum FightAccess
{
    /// <summary>À portée : on peut entrer tout de suite.</summary>
    Open,

    /// <summary>Ils attendent de l'aide, mais il faut s'approcher.</summary>
    TooFar,

    /// <summary>Ils veulent bien, c'est le héros qui ne tient plus debout.</summary>
    Exhausted,

    /// <summary>Ce groupe-là en veut trop au héros.</summary>
    Refused,

    /// <summary>L'assaut est donné : trop tard.</summary>
    Engaged,
}

/// <summary>Règle unique de l'entrée dans un combat : l'icône et la touche ne peuvent pas se contredire.</summary>
public static class FightDoor
{
    /// <summary>À cette humeur ou en dessous (« ils t'en veulent »), un groupe préfère se battre seul.</summary>
    public const int GrudgeMood = -50;

    /// <param name="started">L'assaut est donné.</param>
    /// <param name="mood">Humeur du groupe envers le héros.</param>
    /// <param name="canFight">Le héros a encore la force de se battre.</param>
    /// <param name="distance">Distance au combat, en mètres.</param>
    /// <param name="reach">Distance d'où l'on peut entrer.</param>
    public static FightAccess Of(bool started, int mood, bool canFight, float distance, float reach)
        => started ? FightAccess.Engaged
            : mood <= GrudgeMood ? FightAccess.Refused
            : !canFight ? FightAccess.Exhausted
            : distance > reach ? FightAccess.TooFar
            : FightAccess.Open;
}
