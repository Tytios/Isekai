using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.World;
using Isekai.Simulation.Common;
using Isekai.Simulation.Town;

namespace Isekai.Presentation.Town;

/// <summary>
/// Les groupes d'aventuriers du hall : ils entrent, s'attablent, boivent, rient et trinquent, vont
/// arracher une quête au tableau, puis repartent. Les décisions viennent de <see cref="HallLife"/>.
/// </summary>
public partial class HallCrowd : Node3D
{
    private const float WalkSpeed = 1.7f;

    // Corps, peaux et cheveux viennent des modèles ; les étoffes changent d'une fois sur l'autre.
    private static readonly Color[] Cloth = { new(0.42f, 0.20f, 0.17f), new(0.20f, 0.29f, 0.24f), new(0.21f, 0.25f, 0.37f), new(0.41f, 0.32f, 0.19f), new(0.31f, 0.24f, 0.36f), new(0.29f, 0.28f, 0.28f) };
    private static readonly string[] ClothMaterials = { "vert_sombre", "marine", "bordeaux", "violet_sombre", "tunique", "sauge", "moutarde", "brique", "sarcelle" };

    private readonly List<Patron> _patrons = new();
    private readonly List<(int Group, Node3D Mug)> _fullMugs = new();

    /// <summary>Ce qui est posé devant chaque place.</summary>
    private readonly Dictionary<(int Table, int Seat), (Node3D Node, Dish Dish, bool Empty)> _dishes = new();
    private readonly SeededRandom _random = new(System.Environment.TickCount);
    private HallLife? _life;
    private GuildHallView _hall = null!;
    private IReadOnlyList<UnitVisualResource> _looks = Array.Empty<UnitVisualResource>();

    private sealed class Patron
    {
        public required UnitView View { get; init; }

        public required int Group { get; init; }

        public required int Index { get; init; }

        public required Vector3 Seat { get; init; }

        public required Vector3 Table { get; init; }

        /// <summary>Numéro de sa table (−1 : debout devant les annonces).</summary>
        public required int TableIndex { get; init; }

        public required SeatKind Kind { get; init; }

        public required HeldItemResource? Weapon { get; init; }

        /// <summary>De retour d'une quête ratée : on boit en silence.</summary>
        public required bool Sombre { get; init; }

        public double NextGestureAt { get; set; }

        /// <summary>Posture assise choisie à l'arrivée (accoudé, assoupi…).</summary>
        public string Posture { get; set; } = "Sit_Idle";

        /// <summary>Ses affaires, posées à côté de lui sur la table.</summary>
        public Node3D? Aside { get; set; }

        /// <summary>Il se lève ou change d'idée : ce qu'il allait faire n'a plus cours.</summary>
        public bool Going { get; set; }

        public bool Seated { get; set; }
    }

    /// <summary>Un groupe (de tant de personnes) vient d'arracher un papier au tableau.</summary>
    public event Action<int>? PaperTaken;

    public int Seated => _patrons.Count(p => p.Seated);

    public int Count => _patrons.Count;

    /// <summary>Commandes et tables à débarrasser.</summary>
    public HallService Service { get; private set; } = null!;

    /// <summary>Temps de la salle.</summary>
    public double Now { get; private set; }

    /// <summary>Positions de ceux qui marchent (pour la porte).</summary>
    public IEnumerable<Vector3> Walkers => _patrons.Where(p => !p.Seated).Select(p => p.View.GlobalPosition).Concat(Others());

    /// <summary>Autres personnes présentes (habitants), que la porte doit aussi laisser passer.</summary>
    public Func<IEnumerable<Vector3>> Others { get; set; } = Enumerable.Empty<Vector3>;

    /// <param name="hall">La salle.</param>
    /// <param name="looks">Apparences possibles (les aventuriers du jeu).</param>
    public void SetUp(GuildHallView hall, IReadOnlyList<UnitVisualResource> looks)
    {
        _hall = hall;
        _looks = looks;
        Service = new HallService(_random);
        _life = new HallLife(hall.Seating.Select(t => new HallSeat(t.Seats, t.Kind)).ToList(), hall.BrowseSpots, _random) { IsReady = t => !Service.IsDirty(t) };
    }

    /// <summary>La salle telle qu'on la trouve en entrant : déjà pleine de vie.</summary>
    public void Enter(double now, double hour)
    {
        Clear();
        if (_life is null || _looks.Count == 0)
        {
            return;
        }

        Now = now;
        _life.Settle(now, hour);
        foreach (HallGroup group in _life.Groups)
        {
            SeatAtOnce(group, Welcome(group), now);
        }
    }

    /// <summary>On les trouve installés, leurs plats déjà devant eux.</summary>
    private void SeatAtOnce(HallGroup group, List<Patron> patrons, double now)
    {
        foreach (Patron patron in patrons)
        {
            patron.View.SnapTo(patron.Seat);
            patron.View.FaceNow(patron.Table);
            if (patron.TableIndex >= 0)
            {
                Sit(patron, now);
            }
        }

        Order(group, now, served: true);
    }

    /// <summary>Tout le groupe est assis : il commande. Au bar, le tavernier sert sur-le-champ.</summary>
    private void Order(HallGroup group, double now, bool served)
    {
        if (group.Table < 0)
        {
            return;
        }

        if (group.Kind == SeatKind.Stool)
        {
            if (_random.Next(0, 100) < 88)
            {
                PutDish(group.Table, 0, _random.Next(0, 100) < 80 ? Dish.Mug : Dish.Bottle, quiet: served);
            }

            return;
        }

        IReadOnlyList<Dish> ordered = Service.Seated(group.Table, group.Size, group.Kind == SeatKind.Corner, now, served);
        for (int seat = 0; served && seat < ordered.Count; seat++)
        {
            if (ordered[seat] != Dish.None)
            {
                PutDish(group.Table, seat, ordered[seat], quiet: true);
            }
        }
    }

    public void Clear()
    {
        foreach (Patron patron in _patrons)
        {
            patron.View.QueueFree();
        }

        _patrons.Clear();
        ClearMugs(_ => true);
        foreach (var dish in _dishes.Values)
        {
            dish.Node.QueueFree();
        }

        _dishes.Clear();
        Service.Reset();
    }

    // ───────────────────────────── Sur les tables ─────────────────────────────

    /// <summary>Nom du modèle d'un plat, plein ou vide.</summary>
    public static string ModelOf(Dish dish, bool empty) => dish switch
    {
        Dish.Mug => empty ? "mug_empty" : "mug_full",
        Dish.Stew => empty ? "stew_empty" : "stew",
        Dish.Meal => empty ? "meal_empty" : "meal",
        _ => "bottle",
    };

    /// <summary>Places où il reste quelque chose à débarrasser.</summary>
    public IReadOnlyList<int> DishesOn(int table) => _dishes.Keys.Where(k => k.Table == table).Select(k => k.Seat).ToList();

    /// <summary>Pose un plat devant une place ; ce qui s'y trouvait est repris.</summary>
    public void PutDish(int table, int seat, Dish dish, bool quiet = false, bool empty = false)
    {
        TakeDish(table, seat);
        if (dish == Dish.None || !_hall.Dishes.TryGetValue(ModelOf(dish, empty), out PackedScene? scene))
        {
            return;
        }

        var node = scene.Instantiate<Node3D>();
        AddChild(node);
        node.GlobalPosition = _hall.Seating[table].DishAt(seat);
        node.LookAt(_hall.Seating[table].Seat(seat) with { Y = node.GlobalPosition.Y }, useModelFront: true);
        _dishes[(table, seat)] = (node, dish, empty);
        if (!quiet)
        {
            Game.Instance.Audio.Play(Sfx.MugDown, -4f, 0.95f + (_random.Next(0, 12) / 100f));
        }
    }

    /// <summary>Retire ce qui est devant une place.</summary>
    /// <returns>Le modèle retiré, ou <c>null</c>.</returns>
    public string? TakeDish(int table, int seat)
    {
        if (!_dishes.Remove((table, seat), out var dish))
        {
            return null;
        }

        dish.Node.QueueFree();
        return ModelOf(dish.Dish, dish.Empty);
    }

    /// <summary>A-t-il de quoi boire ?</summary>
    private Node3D? MugOf(Patron patron) => _dishes.TryGetValue((patron.TableIndex, patron.Index), out var d) && d is { Dish: Dish.Mug, Empty: false } ? d.Node : null;

    public void Tick(double now, double hour)
    {
        if (_life is null || _looks.Count == 0)
        {
            return;
        }

        Now = now;
        foreach ((int table, int seat, Dish dish) in Service.Emptied(now))
        {
            PutDish(table, seat, dish, quiet: true, empty: true);
        }

        (IReadOnlyList<HallGroup> arrived, IReadOnlyList<HallGroup> changed, IReadOnlyList<HallGroup> gone) = _life.Tick(now, hour);
        foreach (HallGroup group in arrived)
        {
            foreach (Patron patron in Welcome(group))
            {
                // En file à la porte, puis chacun gagne sa place.
                patron.View.SnapTo(_hall.PlacePosition("door") + new Vector3((patron.Index % 2 * 0.7f) - 0.35f, 0f, 0.1f));
                patron.View.FaceNow(_hall.GlobalPosition);
                if (group.Table < 0)
                {
                    Browse(patron);
                }
                else
                {
                    TakeSeat(patron, group);
                }
            }
        }

        foreach (HallGroup group in changed)
        {
            if (group.Table >= 0 && group.Activity != HallActivity.Feasting)
            {
                LeaveTable(group, now);
            }

            foreach (Patron patron in _patrons.Where(p => p.Group == group.Id).ToList())
            {
                patron.Going = true;
                if (group.Activity == HallActivity.AtBoard)
                {
                    GoToBoard(patron);
                }
                else if (group.Activity == HallActivity.Feasting)
                {
                    // Il lisait les annonces ; finalement, ce sera une chope au bar.
                    Patron seated = SeatFor(patron, group);
                    _patrons[_patrons.IndexOf(patron)] = seated;
                    TakeSeat(seated, group);
                }
                else
                {
                    GoHome(patron);
                }
            }
        }

        foreach (HallGroup group in gone)
        {
            foreach (Patron patron in _patrons.Where(p => p.Group == group.Id).ToList())
            {
                Remove(patron);
            }
        }

        foreach (Patron patron in _patrons.Where(p => p.Seated && now >= p.NextGestureAt).ToList())
        {
            Gesture(patron, now);
        }
    }

    private List<Patron> Welcome(HallGroup group)
    {
        List<UnitVisualResource> looks = _looks.ToList();
        _random.Shuffle(looks);
        // Seul dans un coin, capuche baissée sur les yeux. Au bar, on en croise un de temps en temps.
        bool hooded = _hall.Loners.Count > 0 && (group.Kind == SeatKind.Corner || (group.Size == 1 && _random.Next(0, 100) < 25));
        var patrons = new List<Patron>();
        for (int i = 0; i < group.Size; i++)
        {
            UnitVisualResource look = hooded ? _hall.Loners[(group.Id + i) % _hall.Loners.Count] : looks[i % looks.Count];
            UnitView view = UnitView.Create(Dress(look, recolor: !hooded), $"Patron{group.Id}_{i}");
            AddChild(view);
            view.DimGlow(0.12f);
            patrons.Add(MakePatron(view, look.Weapon, group, i));
        }

        // Une chope pleine devant la place de ceux qui ne sont pas revenus.
        for (int i = group.Size; group.Table >= 0 && i < Math.Min(_hall.Seating[group.Table].Seats, group.Size + group.Missing); i++)
        {
            if (_hall.Dishes.TryGetValue("mug_full", out PackedScene? full))
            {
                var mug = full.Instantiate<Node3D>();
                AddChild(mug);
                mug.GlobalPosition = _hall.Seating[group.Table].DishAt(i);
                _fullMugs.Add((group.Id, mug));
            }
        }

        _patrons.AddRange(patrons);
        return patrons;
    }

    private Patron MakePatron(UnitView view, HeldItemResource? weapon, HallGroup group, int index)
    {
        bool standing = group.Table < 0;
        return new Patron
        {
            View = view,
            Weapon = weapon,
            Sombre = group.IsSombre || group.Kind == SeatKind.Corner,
            Group = group.Id,
            Index = index,
            Kind = group.Kind,
            TableIndex = group.Table,
            Seat = standing ? _hall.PlacePosition($"browse_{group.Spot + 1}") : _hall.Seating[group.Table].Seat(index),
            Table = standing ? _hall.PlacePosition($"browse_{group.Spot + 1}") + Vector3.Forward : _hall.Seating[group.Table].Facing(index),
        };
    }

    private Patron SeatFor(Patron patron, HallGroup group) => MakePatron(patron.View, patron.Weapon, group, patron.Index);

    /// <summary>Le groupe se lève : ce qui reste sur sa table attend la serveuse, ou le tavernier au bar.</summary>
    private void LeaveTable(HallGroup group, double now)
    {
        if (group.Kind != SeatKind.Stool)
        {
            Service.Left(group.Table, now);
            return;
        }

        if (_dishes.TryGetValue((group.Table, 0), out var dish))
        {
            PutDish(group.Table, 0, dish.Dish, quiet: true, empty: true);
            Node3D left = _dishes[(group.Table, 0)].Node;
            GetTree().CreateTimer(6.0).Timeout += () =>
            {
                if (_dishes.TryGetValue((group.Table, 0), out var still) && still.Node == left)
                {
                    TakeDish(group.Table, 0);
                }
            };
        }
    }

    /// <summary>Un groupe rentre d'une quête ratée et s'attable, moins nombreux qu'au départ.</summary>
    /// <param name="size">Aventuriers partis.</param>
    /// <param name="survivors">Aventuriers revenus.</param>
    /// <param name="now">Temps de la salle.</param>
    /// <param name="alreadySeated">On les trouve attablés (le héros vient d'entrer).</param>
    public void Return(int size, int survivors, double now, bool alreadySeated)
    {
        if (_looks.Count == 0 || _life?.Return(now, size, survivors) is not { } group)
        {
            return;
        }

        List<Patron> patrons = Welcome(group);
        if (alreadySeated)
        {
            SeatAtOnce(group, patrons, now);
            return;
        }

        foreach (Patron patron in patrons)
        {
            patron.View.SnapTo(_hall.PlacePosition("door") + new Vector3((patron.Index % 2 * 0.7f) - 0.35f, 0f, 0.1f));
            TakeSeat(patron, group);
        }
    }

    private UnitVisualResource Dress(UnitVisualResource look, bool recolor)
    {
        var dressed = (UnitVisualResource)look.Duplicate();
        dressed.Scale = look.Scale * _random.Next(95, 104) / 100f;
        if (!recolor)
        {
            return dressed;
        }

        Color cloth = Cloth[_random.Next(0, Cloth.Length)];
        var colors = new Godot.Collections.Dictionary<string, Color>();
        foreach (string name in ClothMaterials)
        {
            colors[name] = cloth;
        }

        dressed.MaterialColors = colors;
        return dressed;
    }

    private void Sit(Patron patron, double now)
    {
        patron.Seated = true;
        // L'arme se pose avant de s'asseoir : à table, elle passerait au travers du banc.
        patron.View.SetHeldItems(Enumerable.Empty<HeldItemResource>());
        int mood = _random.Next(0, 100);
        patron.Posture = patron.Kind switch
        {
            SeatKind.Stool => "Stool_Idle",
            // Au fond de la salle : on rumine, ou on a déjà trop bu.
            SeatKind.Corner => mood < 70 ? "Sit_Brood" : mood < 85 ? "Sit_Doze" : "Sit_Idle",
            _ => patron.Sombre && mood < 60 ? "Sit_Brood" : mood >= 95 ? "Sit_Doze" : "Sit_Idle",
        };
        patron.View.Posture = patron.Posture;
        patron.NextGestureAt = now + 1 + (_random.Next(0, 60) / 10.0);
        if (_hall.Belongings.Count > 0 && _random.Next(0, 100) < (patron.Kind == SeatKind.Corner ? 55 : 32))
        {
            var aside = _hall.Belongings[_random.Next(0, _hall.Belongings.Count)].Instantiate<Node3D>();
            AddChild(aside);
            aside.GlobalPosition = _hall.Seating[patron.TableIndex].AsideAt(patron.Index);
            aside.LookAt(patron.Seat with { Y = aside.GlobalPosition.Y }, useModelFront: true);
            patron.Aside = aside;
        }
    }

    private static void Stand(Patron patron)
    {
        patron.Seated = false;
        patron.Aside?.QueueFree();
        patron.Aside = null;
        patron.View.Hold(null);
        patron.View.Posture = null;
        patron.View.SetHeldItems(patron.Weapon is { } weapon ? new[] { weapon } : Enumerable.Empty<HeldItemResource>());
    }

    private async void TakeSeat(Patron patron, HallGroup group)
    {
        await ToSignal(GetTree().CreateTimer(0.01 + (patron.Index * 0.55)), SceneTreeTimer.SignalName.Timeout);
        if (!IsInstanceValid(patron.View) || patron.Going)
        {
            return;
        }

        await patron.View.MoveAlong(_hall.PathBetween(patron.View.GlobalPosition, patron.Seat), WalkSpeed);
        if (patron.Going || !_patrons.Contains(patron))
        {
            return;
        }

        patron.View.FaceTowards(patron.Table);
        Sit(patron, Now);
        if (_patrons.Where(p => p.Group == patron.Group).All(p => p.Seated))
        {
            Order(group, Now, served: false);
        }
    }

    /// <summary>De passage : il va lire les annonces, debout.</summary>
    private async void Browse(Patron patron)
    {
        await patron.View.MoveAlong(_hall.PathBetween(patron.View.GlobalPosition, patron.Seat), WalkSpeed);
        patron.View.FaceTowards(patron.Table);
    }

    private async void GoToBoard(Patron patron)
    {
        Stand(patron);
        Vector3 spot = _hall.PlacePosition($"board_{patron.Index + 1}");
        await patron.View.MoveAlong(_hall.PathBetween(patron.View.GlobalPosition, spot), WalkSpeed);
        patron.View.FaceTowards(_hall.Board.GlobalPosition);
        if (patron.Index == 0)
        {
            await ToSignal(GetTree().CreateTimer(1.6), SceneTreeTimer.SignalName.Timeout);
            if (IsInstanceValid(patron.View) && !patron.View.IsQueuedForDeletion())
            {
                _ = patron.View.PlayAction("Interact");
                PaperTaken?.Invoke(_patrons.Count(p => p.Group == patron.Group));
            }
        }
    }

    private async void GoHome(Patron patron)
    {
        Vector3 door = _hall.PlacePosition("door") + new Vector3((patron.Index % 2 * 0.6f) - 0.3f, 0f, 0.2f);
        await patron.View.MoveAlong(_hall.PathBetween(patron.View.GlobalPosition, door), WalkSpeed);
        Remove(patron);
    }

    private void Remove(Patron patron)
    {
        if (_patrons.Remove(patron))
        {
            patron.View.QueueFree();
            patron.Aside?.QueueFree();
            ClearMugs(id => id == patron.Group);
        }
    }

    private void ClearMugs(Func<int, bool> of)
    {
        foreach ((int _, Node3D mug) in _fullMugs.Where(m => of(m.Group)))
        {
            mug.QueueFree();
        }

        _fullMugs.RemoveAll(m => of(m.Group));
    }

    /// <summary>
    /// Un geste à table. On trinque et on rit à plusieurs, avec un léger décalage ; qui n'a rien devant
    /// lui parle, ou se tait.
    /// </summary>
    private void Gesture(Patron patron, double now)
    {
        if (patron.Sombre || patron.Posture == "Sit_Doze")
        {
            patron.NextGestureAt = now + 8 + (_random.Next(0, 90) / 10.0);
            if (patron.Posture != "Sit_Doze" && MugOf(patron) is not null)
            {
                Act(patron, "Sit_Drink");
            }

            return;
        }

        int roll = _random.Next(0, 100);
        string clip = roll < 34 ? "Sit_Drink" : roll < 72 ? "Sit_Talk" : roll < 88 ? "Sit_Laugh" : "Sit_Toast";
        if (MugOf(patron) is null && clip is "Sit_Drink" or "Sit_Toast")
        {
            clip = "Sit_Talk";
        }

        bool together = clip is "Sit_Laugh" or "Sit_Toast";
        List<Patron> friends = together ? _patrons.Where(p => p.Group == patron.Group && p.Seated && p.Posture != "Sit_Doze").ToList() : new() { patron };
        foreach (Patron friend in friends)
        {
            friend.NextGestureAt = now + 5 + (_random.Next(0, 90) / 10.0);
            float wait = friend == patron ? 0f : _random.Next(5, 35) / 100f;
            string own = clip == "Sit_Toast" && MugOf(friend) is null ? "Sit_Laugh" : clip;
            GetTree().CreateTimer(wait + 0.01f).Timeout += () => Act(friend, own);
        }

        if (clip == "Sit_Toast" && friends.Count(f => MugOf(f) is not null) > 1)
        {
            Game.Instance.Audio.Play(Sfx.Glass, -16f, 0.8f);
        }
    }

    /// <summary>Joue le geste ; pour boire ou trinquer, la chope passe de la table à la main.</summary>
    private async void Act(Patron patron, string clip)
    {
        if (!IsInstanceValid(patron.View) || !patron.Seated)
        {
            return;
        }

        if (patron.Kind == SeatKind.Stool)
        {
            clip = clip == "Sit_Drink" ? "Stool_Drink" : "Stool_Talk";
        }

        Node3D? mug = clip is "Sit_Drink" or "Stool_Drink" or "Sit_Toast" ? MugOf(patron) : null;
        if (mug is not null)
        {
            mug.Visible = false;
            patron.View.Hold(_hall.Mug);
        }

        await patron.View.PlayAction(clip, 0.96f);
        if (mug is not null && IsInstanceValid(patron.View))
        {
            patron.View.Hold(null);
            if (IsInstanceValid(mug))
            {
                mug.Visible = true;
            }
        }
    }
}
