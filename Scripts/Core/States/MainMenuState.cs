namespace Isekai.Core.States;

/// <summary>Menu principal : affiche la scène du menu.</summary>
public sealed class MainMenuState : GameState
{
    public MainMenuState(Game game)
        : base(game)
    {
    }

    public override void Enter()
    {
        Game.Audio.Muffled = false;
        Game.Audio.PlayMusic(Isekai.Simulation.Feel.MusicMood.Menu);
        Game.Scenes.ChangeScene(ScenePaths.MainMenu);
    }
}
