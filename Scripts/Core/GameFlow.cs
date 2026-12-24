using Isekai.Core.States;
using Isekai.Simulation.Common;

namespace Isekai.Core;

/// <summary>
/// Déroulement global du jeu : quel « mode » est actif (menu, exploration, combat…).
/// </summary>
/// <remarks>
/// Enveloppe une <see cref="StateMachine{TStateId}"/> et y enregistre les états du jeu.
/// Pour ajouter un mode : une valeur dans <see cref="GameStateId"/>, une classe dérivée de
/// <see cref="GameState"/> dans <c>Scripts/Core/States</c>, une ligne dans <see cref="Initialize"/>.
/// </remarks>
public sealed class GameFlow : IGameService
{
    private const string LogCategory = "Flow";

    private readonly Game _game;
    private readonly StateMachine<GameStateId> _machine = new();

    public GameFlow(Game game)
    {
        _game = game;
        _machine.StateChanged += OnStateChanged;
    }

    /// <summary>État global actif.</summary>
    public GameStateId? Current => _machine.CurrentId;

    public void Initialize()
    {
        _machine.Register(GameStateId.Boot, new BootState(_game));
        _machine.Register(GameStateId.MainMenu, new MainMenuState(_game));
        _machine.Register(GameStateId.Exploration, new ExplorationState(_game));
        _machine.Register(GameStateId.Prologue, new PrologueState(_game));
        _machine.Register(GameStateId.HeroCreation, new HeroCreationState(_game));
    }

    /// <summary>Passe à l'état global <paramref name="state"/>.</summary>
    public void ChangeState(GameStateId state) => _machine.ChangeState(state);

    public void Update(double delta) => _machine.Update(delta);

    public void Shutdown()
    {
        _machine.Current?.Exit();
    }

    private void OnStateChanged(GameStateId? previous, GameStateId current)
    {
        Log.Info(LogCategory, $"{previous?.ToString() ?? "(aucun)"} → {current}");
        _game.Events.Publish(new GameStateChangedEvent(previous, current));
    }
}
