using Issekai.Simulation.Common;

namespace Issekai.Core.States;

/// <summary>
/// Classe parente des états globaux du jeu. Donne accès à <see cref="Game"/> et fournit
/// des implémentations vides : un état ne redéfinit que ce dont il a besoin.
/// </summary>
public abstract class GameState : IState
{
    protected GameState(Game game) => Game = game;

    /// <summary>Accès aux services du jeu.</summary>
    protected Game Game { get; }

    public virtual void Enter()
    {
    }

    public virtual void Update(double delta)
    {
    }

    public virtual void Exit()
    {
    }
}
