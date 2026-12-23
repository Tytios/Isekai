namespace Isekai.Simulation.Feel;

/// <summary>Morceau de musique à jouer selon la situation.</summary>
public enum MusicMood
{
    None,
    Menu,
    Day,
    Dusk,
    Night,
    Village,

    /// <summary>Hall de la guilde : on y mange, on y boit, on y rit.</summary>
    Tavern,
    Combat,

    /// <summary>Combat mal engagé : ennemi nettement plus fort, ou plusieurs ennemis.</summary>
    GrimCombat,

    /// <summary>Chef de meute ou vétéran.</summary>
    Boss,
}

/// <summary>Choix de la musique : le lieu, l'heure et le danger.</summary>
public static class MusicPicker
{
    /// <summary>Hors combat : le hameau a son thème le jour ; la nature change avec l'heure.</summary>
    /// <param name="hour">Heure du monde (0 à 24).</param>
    /// <param name="inVillage">Le héros est dans un village.</param>
    public static MusicMood Travelling(double hour, bool inVillage)
        => hour is < 5.5 or >= 21 ? MusicMood.Night
            : inVillage ? MusicMood.Village
            : hour is < 7.5 or >= 18 ? MusicMood.Dusk
            : MusicMood.Day;

    /// <summary>En combat : d'autant plus sombre que l'ennemi domine.</summary>
    /// <param name="heroLevel">Niveau du héros.</param>
    /// <param name="highestFoeLevel">Niveau de l'ennemi le plus fort.</param>
    /// <param name="foes">Nombre d'ennemis.</param>
    /// <param name="boss">Un chef ou un vétéran est présent.</param>
    public static MusicMood Fighting(int heroLevel, int highestFoeLevel, int foes, bool boss)
        => boss ? MusicMood.Boss
            : foes >= 3 || highestFoeLevel >= heroLevel + 3 ? MusicMood.GrimCombat
            : MusicMood.Combat;
}
