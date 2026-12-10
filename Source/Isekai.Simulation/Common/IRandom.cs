namespace Isekai.Simulation.Common;

/// <summary>
/// Source de hasard de la simulation.
/// </summary>
/// <remarks>
/// Toute la logique passe par cette interface plutôt que par <c>System.Random</c> directement :
/// le serveur pourra fournir la graine d'un combat (pioche, drops) pour limiter la triche
/// (notes de conception §12), et les tests peuvent rejouer exactement la même partie.
/// </remarks>
public interface IRandom
{
    /// <summary>Entier dans [<paramref name="minInclusive"/>, <paramref name="maxExclusive"/>[.</summary>
    int Next(int minInclusive, int maxExclusive);
}
