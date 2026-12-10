namespace Isekai.Core.States;

/// <summary>
/// Exploration du monde. Pour l'instant, une zone d'essai de la vertical slice : marche case par case,
/// monstres, combats sur le terrain réel. Deviendra le monde en chunks.
/// </summary>
public sealed class ExplorationState : GameState
{
    public ExplorationState(Game game)
        : base(game)
    {
    }

    public override void Enter() => Game.Scenes.ChangeScene(ScenePaths.World);
}
