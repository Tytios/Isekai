using Isekai.Presentation.UI;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Network;

namespace Isekai.Core.States;

/// <summary>
/// Exploration du monde. Chez un ami, il faut d'abord recevoir son monde : on frappe à sa porte, et on ne charge la
/// scène qu'une fois sa réponse arrivée.
/// </summary>
public sealed class ExplorationState : GameState
{
    /// <summary>Entre deux coups à la porte (s) : l'ami charge peut-être encore son propre monde.</summary>
    private const double KnockEvery = 1.0;

    /// <summary>Au-delà (s), on n'attend plus.</summary>
    private const double Patience = 60;

    private bool _waiting;
    private double _waited;
    private double _nextKnock;

    public ExplorationState(Game game)
        : base(game)
    {
    }

    public override void Enter()
    {
        if (Game.Net.NextVisit is { } visit)
        {
            Game.Net.NextVisit = null;
            if (!Game.Net.Join(visit))
            {
                // Différé : on ne change pas d'état au milieu d'un changement d'état.
                Godot.Callable.From(OnFailed).CallDeferred();
                return;
            }
        }

        if (Game.Net.Role != NetRole.Client)
        {
            Game.Scenes.ChangeScene(ScenePaths.World);
            return;
        }

        _waiting = true;
        _waited = _nextKnock = 0;
        Game.Net.MessageReceived += OnMessage;
        Game.Net.ConnectionFailed += OnFailed;
        Game.Net.PeerLeft += OnLeft;
        if (Godot.DisplayServer.GetName() != "headless")
        {
            Game.Loading.Open();
            Game.Loading.Report(0f, "On frappe à la porte de ton ami…");
        }
    }

    public override void Update(double delta)
    {
        if (!_waiting)
        {
            return;
        }

        _waited += delta;
        if (_waited > Patience)
        {
            GiveUp("Ton ami n'a pas répondu.");
        }
        else if (_waited >= _nextKnock && Game.Net.IsConnected)
        {
            _nextKnock = _waited + KnockEvery;
            Game.Net.Send(1, new KnockMessage(NetMessage.Version, Game.Saves.HeroId));
        }
    }

    public override void Exit() => StopWaiting();

    private void OnMessage(long peer, NetMessage message)
    {
        if (message is WelcomeMessage { Accepted: false } refusal)
        {
            GiveUp(refusal.Reason);
        }
        else if (message is WorldMessage world)
        {
            StopWaiting();
            Game.Saves.Visit(world.World, world.Memory, new HexCoord(world.Q, world.R));
            Game.Scenes.ChangeScene(ScenePaths.World);
        }
    }

    private void OnFailed() => GiveUp("Impossible de joindre ton ami.");

    private void OnLeft(long peer) => GiveUp("Ton ami a fermé sa partie.");

    private void GiveUp(string reason)
    {
        StopWaiting();
        Log.Warning("Visite", reason);
        Game.Net.Farewell = reason;
        Game.Net.Stop();
        Game.Loading.Cancel();
        Game.Flow.ChangeState(GameStateId.MainMenu);
    }

    private void StopWaiting()
    {
        if (!_waiting)
        {
            return;
        }

        _waiting = false;
        Game.Net.MessageReceived -= OnMessage;
        Game.Net.ConnectionFailed -= OnFailed;
        Game.Net.PeerLeft -= OnLeft;
    }
}
