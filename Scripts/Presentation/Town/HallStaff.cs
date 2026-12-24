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
/// Le personnel d'une salle en action : les serveuses vont et viennent entre les cuisines et les tables, posent les plats, reprennent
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
    private TavernView _hall = null!;
    private int _session;
    private bool _keeperAway;

    private HallCrowd Crowd => _hall.Crowd;

    private double Now => Crowd.Now;

    public void SetUp(TavernView hall, IEnumerable<(UnitView View, Node3D? Tray)> waitresses, UnitView? barkeeper)
    {
        _hall = hall;
        _waitresses.AddRange(waitresses);
        _barkeeper = barkeeper;
    }

    /// <summary>Combien de serveuses sont dans les cuisines en ce moment.</summary>
    public int InKitchen => _waitresses.Count(w => !_hall.InRoom(w.View.GlobalPosition));

    public int Waitresses => _waitresses.Count;

    /// <summary>
    /// Le tenancier laisse son comptoir pour séparer deux bagarreurs ; <see cref="ReleaseKeeper"/> l'y ramène.
    /// </summary>
    public UnitView? CallKeeper()
    {
        if (_barkeeper is null || _keeperAway || _barkeeper.Frozen || !_hall.InRoom(_barkeeper.GlobalPosition))
        {
            return null;
        }

        _keeperAway = true;
        _barkeeper.Halt();
        _barkeeper.Hold(null);
        return _barkeeper;
    }

    public async void ReleaseKeeper()
    {
        if (_barkeeper is null || !_keeperAway)
        {
            return;
        }

        int session = _session;
        Vector3 post = _hall.PlacePosition("bar");
        await _barkeeper.MoveAlong(_hall.PathAroundBar(_barkeeper.GlobalPosition, post), WalkSpeed);
        if (_session == session)
        {
            _barkeeper.FaceTowards(post + Vector3.Right);
            _keeperAway = false;
        }
    }

    /// <summary>Le héros entre : le service reprend.</summary>
    public void Enter()
    {
        int session = ++_session;
        _keeperAway = false;
        for (int i = 0; i < _waitresses.Count; i++)
        {
            (UnitView view, Node3D? tray) = _waitresses[i];
            view.SnapTo(Station(i));
            view.FaceNow(_hall.PlacePosition("kitchen_door"));
            view.NameShown = false;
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

    /// <summary>
    /// La vie d'une serveuse. Elle ne reste jamais plantée dans la salle : elle sort des cuisines les bras
    /// chargés, sert ou débarrasse, et y retourne. S'il n'y a rien à faire, elle y reste, sauf pour une
    /// petite tournée de temps en temps.
    /// </summary>
    private async Task Serve(UnitView view, Node3D? tray, int index, int session)
    {
        // La première est déjà en route quand le héros entre : il ne trouve pas une salle sans service.
        await Pause(view, 0.3 + (index * 2.5));
        double nextRound = index == 0 ? 0 : _random.Next(12, 40);
        double waited = 0;
        while (_session == session)
        {
            if (Crowd.Service.Next(Now) is { } task)
            {
                waited = 0;
                await (task.Kind == ServiceKind.Bring ? Bring(view, tray, task, session) : Clear(view, tray, task, session));
                continue;
            }

            if (_hall.InRoom(view.GlobalPosition))
            {
                await GoToKitchen(view, index);
                continue;
            }

            if (waited >= nextRound && Crowd.LivelyTables is { Count: > 0 } tables)
            {
                waited = 0;
                nextRound = _random.Next(20, 50);
                await Round(view, tables[_random.Next(0, tables.Count)]);
                continue;
            }

            double pause = 0.8 + (_random.Next(0, 10) / 10.0);
            waited += pause;
            await Pause(view, pause);
        }
    }

    /// <summary>Tout va bien par ici ? Deux mots avec une tablée, puis elle s'en retourne.</summary>
    private async Task Round(UnitView view, int table)
    {
        int session = _session;
        HallTable at = _hall.Seating[table];
        await Go(view, at.ServeFrom(0, view.GlobalPosition));
        if (_session != session)
        {
            return;
        }

        view.FaceTowards(at.Middle);
        Crowd.Greet(table, -1, view);
        await Pause(view, 3.6);
    }

    private async Task Bring(UnitView view, Node3D? tray, ServiceTask task, int session)
    {
        // On prépare le plateau en cuisine, à l'abri des regards.
        await GoToKitchen(view, _waitresses.FindIndex(w => w.View == view));
        await Pause(view, 1.2 + (_random.Next(0, 15) / 10.0));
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

        Game.Instance.Audio.PlayAt(Sfx.Glass, view.GlobalPosition, -14f, 1.2f);
        await Pause(view, 0.5);
        HallTable table = _hall.Seating[task.Table];
        foreach ((int seat, Dish dish) in task.Dishes)
        {
            if (_session != session || !Crowd.Service.IsValid(task))
            {
                break;
            }

            await Go(view, table.ServeFrom(seat, view.GlobalPosition));
            view.FaceTowards(table.DishAt(seat));
            Crowd.Greet(task.Table, seat, view);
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
        view.Hold(_hall.Ware.Held.GetValueOrDefault("cloth"));
        await view.PlayAction("Carry_Wipe");
        view.Hold(null);
        if (_session != session)
        {
            return;
        }

        Crowd.Service.Done(task, Now);
        await GoToKitchen(view, _waitresses.FindIndex(w => w.View == view));
        if (_session == session)
        {
            load.ForEach(Unload);
            Game.Instance.Audio.PlayAt(Sfx.MugDown, view.GlobalPosition, -4f, 0.9f);
        }
    }

    /// <summary>Le coin de chacune dans les cuisines, hors de vue de la salle.</summary>
    private Vector3 Station(int index) => _hall.PlacePosition($"kitchen_{index + 1}");

    private async Task GoToKitchen(UnitView view, int index)
    {
        if (view.GlobalPosition.DistanceTo(Station(index)) > 0.3f)
        {
            await Go(view, Station(index));
        }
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
            view.Hold(_hall.Ware.Held.GetValueOrDefault("mug"));
            await view.PlayAction("Interact");
            await view.MoveAlong(new[] { post }, 1.0f);
            view.FaceTowards(post + Vector3.Right);
            view.Hold(null);
            Game.Instance.Audio.PlayAt(Sfx.MugDown, post + Vector3.Up, -3f);
        }
    }

    private Node3D? Load(Node3D? tray, string model, int slot)
    {
        if (tray is null || !_hall.Ware.Dishes.TryGetValue(model, out PackedScene? scene))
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

    /// <summary>
    /// Marche jusqu'à un point de la salle ou des cuisines. La recherche de chemin ne connaît que la
    /// salle : la porte des cuisines sert de passage de l'une aux autres.
    /// </summary>
    private async Task Go(UnitView view, Vector3 to)
    {
        Vector3 from = view.GlobalPosition;
        Vector3 door = _hall.PlacePosition("kitchen_door");
        Vector3 inside = _hall.PlacePosition("kitchen_in");
        var path = new List<Vector3>();
        if (!_hall.InRoom(from))
        {
            path.Add(inside);
            from = door;
            path.Add(door);
        }

        if (_hall.InRoom(to))
        {
            path.AddRange(_hall.PathBetween(from, to));
        }
        else
        {
            if (_hall.InRoom(view.GlobalPosition))
            {
                path.AddRange(_hall.PathBetween(from, door));
            }
            else
            {
                path.Clear();
            }

            path.Add(inside);
            path.Add(to);
        }

        view.NameShown = true;
        int session = _session;
        await view.MoveAlong(path, WalkSpeed);
        if (_session == session)
        {
            view.NameShown = _hall.InRoom(view.GlobalPosition);
        }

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
        while (view.Frozen || (_keeperAway && view == _barkeeper));
    }
}
