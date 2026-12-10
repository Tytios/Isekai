namespace Issekai.Core;

// Catalogue des événements globaux publiés sur Game.Events.
// Exception volontaire à la règle « une classe par fichier » : ce sont de simples messages
// de données, plus lisibles regroupés au même endroit. Les événements propres à un système
// (combat, monde…) vivront dans le dossier de ce système.

/// <summary>Le jeu est passé d'un état global à un autre.</summary>
public readonly record struct GameStateChangedEvent(GameStateId? Previous, GameStateId Current);

/// <summary>Le chargement d'une scène commence.</summary>
public readonly record struct SceneLoadStartedEvent(string ScenePath);

/// <summary>Une scène est chargée et affichée.</summary>
public readonly record struct SceneLoadedEvent(string ScenePath);
