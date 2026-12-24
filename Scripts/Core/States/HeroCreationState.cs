using Isekai.Simulation.Feel;

namespace Isekai.Core.States;

/// <summary>Création du personnage, devant le miroir. Elle mène au monde.</summary>
public sealed class HeroCreationState : GameState
{
    public HeroCreationState(Game game)
        : base(game)
    {
    }

    public override void Enter()
    {
        Game.Audio.Muffled = false;
        Game.Audio.PlayMusic(MusicMood.Village);
        Game.Scenes.ChangeScene(ScenePaths.HeroCreation);
    }
}
