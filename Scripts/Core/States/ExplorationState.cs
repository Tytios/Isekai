namespace Issekai.Core.States;

/// <summary>
/// Exploration du monde. Pour l'instant, affiche le bac à sable hexagonal qui sert à valider
/// la grille, la caméra et la sélection de case. Deviendra le monde en chunks.
/// </summary>
public sealed class ExplorationState : GameState
{
    public ExplorationState(Game game)
        : base(game)
    {
    }

    public override void Enter() => Game.Scenes.ChangeScene(ScenePaths.HexSandbox);
}
