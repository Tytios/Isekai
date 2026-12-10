namespace Issekai.Core.States;

/// <summary>Menu principal : affiche la scène du menu.</summary>
public sealed class MainMenuState : GameState
{
    public MainMenuState(Game game)
        : base(game)
    {
    }

    public override void Enter() => Game.Scenes.ChangeScene(ScenePaths.MainMenu);
}
