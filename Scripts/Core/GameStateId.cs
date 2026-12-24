namespace Isekai.Core;

/// <summary>
/// États globaux du jeu. Chaque état est implémenté par une classe de
/// <c>Scripts/Core/States</c> et enregistré dans <see cref="GameFlow"/>.
/// </summary>
public enum GameStateId
{
    /// <summary>Démarrage : initialisation, puis passage au menu.</summary>
    Boot,

    /// <summary>Menu principal.</summary>
    MainMenu,

    /// <summary>Exploration du monde en temps réel. Pour l'instant : bac à sable hexagonal.</summary>
    Exploration,

    /// <summary>Introduction dessinée, au début d'une nouvelle partie.</summary>
    Prologue,

    /// <summary>Création du personnage, juste après l'introduction.</summary>
    HeroCreation,

    // À venir : SafeZone (lieu sûr : deck, repos), Combat (tour par tour instancié).
}
