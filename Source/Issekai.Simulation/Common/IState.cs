namespace Issekai.Simulation.Common;

/// <summary>
/// Un état d'une <see cref="StateMachine{TStateId}"/> : état global du jeu, phase d'un tour
/// de combat, comportement d'un monstre…
/// </summary>
public interface IState
{
    /// <summary>Appelé quand la machine entre dans cet état.</summary>
    void Enter();

    /// <summary>Appelé à chaque mise à jour tant que l'état est actif.</summary>
    /// <param name="delta">Temps écoulé depuis la mise à jour précédente, en secondes.</param>
    void Update(double delta);

    /// <summary>Appelé quand la machine quitte cet état.</summary>
    void Exit();
}
