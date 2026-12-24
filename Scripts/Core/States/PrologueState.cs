using Isekai.Simulation.Feel;

namespace Isekai.Core.States;

/// <summary>Introduction dessinée d'une nouvelle partie. Elle mène à la création du personnage.</summary>
public sealed class PrologueState : GameState
{
    public PrologueState(Game game)
        : base(game)
    {
    }

    public override void Enter()
    {
        Game.Audio.Muffled = false;
        Game.Audio.PlayMusic(MusicMood.Night);
        Game.Scenes.ChangeScene(ScenePaths.Prologue);
    }
}
