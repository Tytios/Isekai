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
    Combat,

    /// <summary>Combat mal engagé : ennemi nettement plus fort, ou plusieurs ennemis.</summary>
    GrimCombat,

    /// <summary>Chef de meute ou vétéran.</summary>
    Boss,

    /// <summary>La campagne sous la neige.</summary>
    Snow,

    Capital,

    /// <summary>Un donjon qu'on explore.</summary>
    Dungeon,

    /// <summary>Plus bas que les autres : là où l'eau monte, là où l'on n'y voit rien.</summary>
    Deep,
}

/// <summary>Où l'on se promène.</summary>
public enum MusicPlace
{
    Wild,
    Village,
    Capital,
    Dungeon,
    Deep,
}

/// <summary>Choix de la musique : le lieu, l'heure et le danger.</summary>
public static class MusicPicker
{
    /// <summary>Hors combat : le hameau a son thème le jour ; la nature change avec l'heure.</summary>
    /// <param name="hour">Heure du monde (0 à 24).</param>
    /// <param name="place">Où est le héros.</param>
    /// <param name="snowing">La neige tombe, ou tient au sol.</param>
    public static MusicMood Travelling(double hour, MusicPlace place, bool snowing = false)
        => place == MusicPlace.Deep ? MusicMood.Deep
            : place == MusicPlace.Dungeon ? MusicMood.Dungeon
            : hour is < 5.5 or >= 21 ? MusicMood.Night
            : place == MusicPlace.Capital ? MusicMood.Capital
            : place == MusicPlace.Village ? MusicMood.Village
            : snowing ? MusicMood.Snow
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
