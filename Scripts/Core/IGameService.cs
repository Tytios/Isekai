namespace Issekai.Core;

/// <summary>
/// Contrat commun des services globaux gérés par <see cref="Game"/>
/// (scènes, plateforme, déroulement du jeu, et plus tard audio, sauvegarde, réseau…).
/// </summary>
/// <remarks>
/// <see cref="Game"/> initialise les services dans l'ordre où il les crée, les met à jour à chaque
/// image dans ce même ordre, et les arrête dans l'ordre inverse. Un service peut donc compter
/// sur ceux créés avant lui.
/// </remarks>
public interface IGameService
{
    /// <summary>Prépare le service. Appelé une fois, au démarrage du jeu.</summary>
    void Initialize();

    /// <summary>Mise à jour à chaque image.</summary>
    /// <param name="delta">Temps écoulé depuis l'image précédente, en secondes.</param>
    void Update(double delta);

    /// <summary>Libère les ressources. Appelé une fois, à la fermeture du jeu.</summary>
    void Shutdown();
}
