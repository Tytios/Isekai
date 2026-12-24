using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Isekai.Core;
using Isekai.Presentation.World;
using Isekai.Simulation.Common;
using Isekai.Simulation.Town;

namespace Isekai.Presentation.Town;

/// <summary>
/// Le personnel du hall en action : les serveuses vont du bar aux tables, posent les plats, reprennent
/// les chopes vides et essuient les tables quittées ; le tavernier tire la bière. Les décisions viennent
/// de <see cref="HallService"/>, ce qu'il y a sur les tables appartient à <see cref="HallCrowd"/>.
/// </summary>
/// <remarks>
/// Chaque personne suit sa propre boucle asynchrone. <see cref="_session"/> change quand le héros sort :
/// les boucles en cours s'arrêtent à leur prochaine étape.
/// </remarks>
public partial class HallStaff : Node
{
    private const float WalkSpeed = 1.25f;

    private readonly SeededRandom _random = new(System.Environment.TickCount + 5);
    private readonly List<(UnitView View, Node3D? Tray)> _waitresses = new();
    private readonly List<Node3D> _onTray = new();
    private UnitView? _barkeeper;
    private GuildHallView _hall = null!;
    private int _session;

    private HallCrowd Crowd => _hall.Crowd;

    private double Now => Crowd.Now;

    public void SetUp(GuildHallView hall, IEnumerable<(UnitView View, Node3D? Tray)> waitresses, UnitView? barkeeper)
    {
        _hall = hall;
        _waitresses.AddRange(waitresses);
        _barkeeper = barkeeper;
    }

    /// <summary>Le héros entre : le service reprend.</summary>
    public void Enter()
    {
        int session = ++_session;
        for (int i = 0; i < _waitresses.Count; i++)
        {
            (UnitView view, Node3D? tray) = _waitresses[i];
            view.SnapTo(_hall.PlacePosition($"wait_{i + 1}"));
            view.FaceNow(_hall.GlobalPosition);
            _ = Serve(view, tray, i, session);
        }

        if (_barkeeper is not null)
        {
            _barkeeper.SnapTo(_hall.PlacePosition("bar"));
            _barkeeper.FaceNow(_barkeeper.GlobalPosition + Vector3.Right);
            _ = KeepBar(_barkeeper, session);
        }
    }

    public void Leave()
    {
        _session++;
        foreach (Node3D item in _onTray.Where(IsInstanceValid))
        {
            item.QueueFree();
        }

        _onTray.Clear();
        foreach ((UnitView view, _) in _waitresses)
        {
            view.Hold(null);
            view.Halt();
        }
    }

    private async Task Serve(UnitView view, Node3D? tray, int index, int session)
    {
        await Pause(view, 0.4 + (index * 1.3));
        while (_session == session)
        {
            if (Crowd.Service.Next(Now) is not { } task)
            {
                // Rien à faire : un tour de salle, un regard aux tables.
                if (_random.Next(0, 100) < 30)
                {
                    await Go(view, _hall.PlacePosition($"wait_{_random.Next(1, 5)}"));
                    view.FaceTowards(_hall.GlobalPosition);
                }

                await Pause(view, 1.5 + (_random.Next(0, 20) / 10.0));
                continue;
            }

            if (task.Kind == ServiceKind.Bring)
            {
                await Bring(view, tray, task, session);
            }
            else
            {
                await Clear(view, tray, task, session);
            }
        }
    }

    private async Task Bring(UnitView view, Node3D? tray, ServiceTask task, int session)
    {
        await GoToBar(view);
        if (_session != session)
        {
            return;
        }

        var load = new Dictionary<int, Node3D>();
        foreach ((int seat, Dish dish) in task.Dishes)
        {
            if (Load(tray, HallCrowd.ModelOf(dish, empty: false), load.Count) is { } item)
            {
                load[seat] = item;
            }
        }

        Game.Instance.Audio.Play(Sfx.Glass, -20f, 1.2f);
        await Pause(view, 0.7);
        HallTable table = _hall.Seating[task.Table];
        foreach ((int seat, Dish dish) in task.Dishes)
        {
            if (_session != session || !Crowd.Service.IsValid(task))
            {
                break;
            }

            await Go(view, table.ServeFrom(seat, view.GlobalPosition));
            view.FaceTowards(table.DishAt(seat));
            // Le plat change de main au creux du geste.
            await view.PlayAction("Carry_Place", 0.66f);
            if (_session != session || !Crowd.Service.IsValid(task))
            {
                break;
            }

            Unload(load.GetValueOrDefault(seat));
            Crowd.PutDish(task.Table, seat, dish);
            await Pause(view, 0.6);
        }

        load.Values.ToList().ForEach(Unload);
        if (_session == session)
        {
            Crowd.Service.Done(task, Now);
        }
    }

    private async Task Clear(UnitView view, Node3D? tray, ServiceTask task, int session)
    {
        HallTable table = _hall.Seating[task.Table];
        var load = new List<Node3D>();
        foreach (int seat in Crowd.DishesOn(task.Table))
        {
            await Go(view, table.ServeFrom(seat, view.GlobalPosition));
            view.FaceTowards(table.DishAt(seat));
            await view.PlayAction("Carry_Place", 0.66f);
            if (_session != session)
            {
                return;
            }

            if (Crowd.TakeDish(task.Table, seat) is { } model && Load(tray, model, load.Count) is { } item)
            {
                load.Add(item);
            }

            await Pause(view, 0.5);
        }

        await Go(view, table.ServeFrom(0, view.GlobalPosition));
        view.FaceTowards(table.Middle);
        view.Hold(_hall.Cloth);
        await view.PlayAction("Carry_Wipe");
        view.Hold(null);
        if (_session != session)
        {
            return;
        }

        Crowd.Service.Done(task, Now);
        await GoToBar(view);
        if (_session == session)
        {
            load.ForEach(Unload);
            Game.Instance.Audio.Play(Sfx.MugDown, -10f, 0.9f);
        }
    }

    private async Task GoToBar(UnitView view)
    {
        await Go(view, _hall.PlacePosition("pickup"));
        view.FaceTowards(view.GlobalPosition + Vector3.Left);
    }

    /// <summary>Le tavernier essuie ses chopes, va au tonneau, revient poser la bière.</summary>
    private async Task KeepBar(UnitView view, int session)
    {
        Vector3 post = _hall.PlacePosition("bar");
        while (_session == session)
        {
            await Pause(view, 9 + _random.Next(0, 12));
            if (_session != session)
            {
                return;
            }

            // Derrière le comptoir, il n'y a qu'un couloir : tout droit.
            Vector3 barrel = _hall.PlacePosition($"barrel_{_random.Next(1, 3)}");
            await view.MoveAlong(new[] { barrel }, 1.0f);
            view.FaceTowards(barrel + Vector3.Left);
            await Pause(view, 0.4);
            view.Hold(_hall.Mug);
            await view.PlayAction("Interact");
            await view.MoveAlong(new[] { post }, 1.0f);
            view.FaceTowards(post + Vector3.Right);
            view.Hold(null);
            Game.Instance.Audio.Play(Sfx.MugDown, -8f);
        }
    }

    private Node3D? Load(Node3D? tray, string model, int slot)
    {
        if (tray is null || !_hall.Dishes.TryGetValue(model, out PackedScene? scene))
        {
            return null;
        }

        var item = scene.Instantiate<Node3D>();
        tray.AddChild(item);
        float angle = (slot * Mathf.Tau / 4f) + 0.4f;
        item.Position = new Vector3(Mathf.Cos(angle) * 0.10f, 0.018f + (slot / 4 * 0.05f), Mathf.Sin(angle) * 0.10f);
        _onTray.Add(item);
        return item;
    }

    private void Unload(Node3D? item)
    {
        if (item is not null && _onTray.Remove(item))
        {
            item.QueueFree();
        }
    }

    private async Task Go(UnitView view, Vector3 to)
    {
        await view.MoveAlong(_hall.PathBetween(view.GlobalPosition, to), WalkSpeed);
        await Pause(view, 0);
    }

    /// <summary>Attend, puis attend encore tant que le héros lui parle.</summary>
    private async Task Pause(UnitView view, double seconds)
    {
        do
        {
            await ToSignal(GetTree().CreateTimer(Math.Max(0.02, seconds)), SceneTreeTimer.SignalName.Timeout);
            seconds = 0.2;
        }
        while (view.Frozen);
    }
}
