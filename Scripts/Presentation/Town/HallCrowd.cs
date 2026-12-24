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
/// Les clients de la salle : ils entrent, s'attablent, conversent, vont arracher une quête au tableau
/// s'il y en a un, puis repartent. Les décisions viennent de <see cref="HallLife"/> (qui vient, où, combien
/// de temps) et de <see cref="TableTalk"/> (ce qui se dit à table).
/// </summary>
public partial class HallCrowd : Node3D
{
    private const float WalkSpeed = 1.7f;

    // Corps, peaux et cheveux viennent des modèles ; les étoffes changent d'une fois sur l'autre.
    private static readonly Color[] Cloth = { new(0.42f, 0.20f, 0.17f), new(0.20f, 0.29f, 0.24f), new(0.21f, 0.25f, 0.37f), new(0.41f, 0.32f, 0.19f), new(0.31f, 0.24f, 0.36f), new(0.29f, 0.28f, 0.28f) };
    private static readonly string[] ClothMaterials = { "vert_sombre", "marine", "bordeaux", "violet_sombre", "tunique", "sauge", "moutarde", "brique", "sarcelle" };

    /// <summary>Carnations des gens du pays : cinq modèles, mais personne n'a deux fois la même tête.</summary>
    private static readonly Color[] Skins = new Color[] { new(0.68f, 0.45f, 0.36f), new(0.62f, 0.36f, 0.27f), new(0.52f, 0.31f, 0.175f), new(0.40f, 0.235f, 0.130f), new(0.285f, 0.135f, 0.070f), new(0.150f, 0.066f, 0.036f), new(0.062f, 0.028f, 0.018f) }.Select(c => c.LinearToSrgb()).ToArray();
    private static readonly Color[] Hair = new Color[] { new(0.055f, 0.030f, 0.020f), new(0.014f, 0.014f, 0.024f), new(0.30f, 0.18f, 0.065f), new(0.26f, 0.25f, 0.25f), new(0.115f, 0.055f, 0.026f), new(0.150f, 0.036f, 0.018f) }.Select(c => c.LinearToSrgb()).ToArray();
    private static readonly string[] SkinMaterials = { "peau_porcelaine", "peau_claire", "peau_rosee", "peau_doree", "peau_olive", "peau_cuivree", "peau_brune", "peau_ebene" };
    private static readonly string[] HairMaterials = { "cheveux_bruns", "cheveux_noirs", "cheveux_roux", "cheveux_blonds", "cheveux_chatains", "cheveux_auburn" };

    private readonly List<Patron> _patrons = new();
    private readonly List<(int Group, Node3D Mug)> _fullMugs = new();

    /// <summary>Ce qui est posé devant chaque place.</summary>
    private readonly Dictionary<(int Table, int Seat), (Node3D Node, Dish Dish, bool Empty)> _dishes = new();
    private readonly SeededRandom _random = new(System.Environment.TickCount);
    private HallLife? _life;
    private TavernView _hall = null!;
    private IReadOnlyList<UnitVisualResource> _looks = Array.Empty<UnitVisualResource>();
    private IReadOnlyList<UnitVisualResource> _locals = Array.Empty<UnitVisualResource>();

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

        /// <summary>Échelle du personnage, donc de son arme.</summary>
        public required float Scale { get; init; }

        /// <summary>Quelqu'un du pays, sans arme ni aventure.</summary>
        public required bool Local { get; init; }

        /// <summary>De retour d'une quête ratée : on boit en silence.</summary>
        public required bool Sombre { get; init; }

        /// <summary>Qui il est dans la conversation : sa table et sa place.</summary>
        public int Id => (TableIndex * 10) + Index;

        /// <summary>Fin de son geste en cours (temps des conversations).</summary>
        public double BusyUntil { get; set; }

        /// <summary>Numéro de son dernier geste : un geste interrompu ne range pas la chope du suivant.</summary>
        public int Gestures { get; set; }

        /// <summary>Sa chope est dans sa main, plus sur la table.</summary>
        public bool Holding { get; set; }

        /// <summary>Son geste en cours.</summary>
        public TalkMove? Doing { get; set; }

        /// <summary>L'objet de la table qu'il a en main (gobelet, bouteille), caché le temps du geste.</summary>
        public Node3D? Lifted { get; set; }

        /// <summary>Posture assise choisie à l'arrivée (accoudé, assoupi…).</summary>
        public string Posture { get; set; } = "Sit_Idle";

        /// <summary>Ses affaires, posées à côté de lui sur la table.</summary>
        public Node3D? Aside { get; set; }

        /// <summary>Ce que sont ces affaires : ses gestes en dépendent.</summary>
        public Belonging Thing { get; set; }

        /// <summary>Sa place au râtelier (−1 : son arme n'y est pas).</summary>
        public int RackSlot { get; set; } = -1;

        /// <summary>Son arme, couchée sous le banc faute de place au râtelier.</summary>
        public Node3D? Laid { get; set; }

        /// <summary>Il se lève ou change d'idée : ce qu'il allait faire n'a plus cours.</summary>
        public bool Going { get; set; }

        public bool Seated { get; set; }
    }

    /// <summary>Un groupe (de tant de personnes) vient d'arracher un papier au tableau.</summary>
    public event Action<int>? PaperTaken;

    public int Seated => _patrons.Count(p => p.Seated);

    public int Count => _patrons.Count;

    /// <summary>Combien sont des gens du pays (sondes).</summary>
    public int Locals => _patrons.Count(p => p.Local);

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
    /// <param name="locals">Gens du pays ; aucun au hall de la guilde.</param>
    public void SetUp(TavernView hall, IReadOnlyList<UnitVisualResource> looks, IReadOnlyList<UnitVisualResource> locals)
    {
        _hall = hall;
        _looks = looks;
        _locals = locals;
        _brawl = new TavernBrawl(_random);
        Service = new HallService(_random);
        _life = new HallLife(hall.Seating.Select(t => new HallSeat(t.Seats, t.Kind)).ToList(), hall.BrowseSpots, _random) { IsReady = t => !Service.IsDirty(t), HasBoard = hall.BoardAt is not null, HasRooms = hall.HasRooms, Locals = locals.Count > 0 ? HallLife.VillageLocals : _ => 0 };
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
        _brawl.Settle(now);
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
                if (KeepsWeapon(patron) is false && _hall.Rack?.Reserve() is >= 0 and var slot)
                {
                    PutOnRack(patron, slot);
                }

                Sit(patron);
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

        // Celui qui commande lève le bras vers la salle.
        if (!served && _patrons.FirstOrDefault(p => p.Group == group.Id && Service.Wants(p.TableIndex, p.Index)) is { Sombre: false } caller)
        {
            Later(0.7, () => Act(caller, TalkMove.Call, null));
        }
    }

    public void Clear()
    {
        foreach (Patron patron in _patrons)
        {
            patron.View.QueueFree();
            patron.Aside?.QueueFree();
            patron.Laid?.QueueFree();
        }

        _patrons.Clear();
        _circles.Clear();
        _fight = null;
        _hall.Rack?.Clear();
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
        if (dish == Dish.None || !_hall.Ware.Dishes.TryGetValue(ModelOf(dish, empty), out PackedScene? scene))
        {
            return;
        }

        var node = scene.Instantiate<Node3D>();
        if (dish == Dish.Bottle)
        {
            // La bouteille et son gobelet : deux objets, qui se prennent l'un sans l'autre.
            node.Name = "Bottle";
            node.Position = new Vector3(0.08f, 0f, -0.02f);
            var both = new Node3D();
            both.AddChild(node);
            if (_hall.Ware.Dishes.TryGetValue("goblet", out PackedScene? goblet))
            {
                var cup = goblet.Instantiate<Node3D>();
                cup.Name = "Goblet";
                cup.Position = new Vector3(-0.07f, 0f, 0.05f);
                both.AddChild(cup);
            }

            node = both;
        }

        AddChild(node);
        node.GlobalPosition = _hall.Seating[table].DishAt(seat);
        node.LookAt(_hall.Seating[table].Seat(seat) with { Y = node.GlobalPosition.Y }, useModelFront: true);
        // Elle se vide pendant qu'il boit : la vide n'apparaît que lorsqu'il la repose.
        node.Visible = !_patrons.Any(p => p.Holding && p.TableIndex == table && p.Index == seat);
        _dishes[(table, seat)] = (node, dish, empty);
        if (!quiet)
        {
            Game.Instance.Audio.PlayAt(Sfx.MugDown, node.GlobalPosition, 0f, 0.95f + (_random.Next(0, 12) / 100f));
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

    public void Tick(double now, double hour)
    {
        if (_life is null || _looks.Count == 0)
        {
            return;
        }

        double passed = now - Now;
        Now = now;
        if (BrawlTick(now, hour, passed))
        {
            return;
        }

        foreach ((int table, int seat, Dish dish) in Service.Emptied(now))
        {
            PutDish(table, seat, dish, quiet: true, empty: true);
            // Encore soif : un bras se lève, une fois sur deux.
            if (Service.Wants(table, seat) && _random.Next(0, 100) < 55
                && _patrons.FirstOrDefault(p => p.TableIndex == table && p.Index == seat && p.Seated) is { Sombre: false } thirsty && thirsty.BusyUntil < _talkTime)
            {
                Act(thirsty, TalkMove.Call, null);
            }
        }

        (IReadOnlyList<HallGroup> arrived, IReadOnlyList<HallGroup> changed, IReadOnlyList<HallGroup> gone) = _life.Tick(now, hour);
        foreach (HallGroup group in arrived)
        {
            foreach (Patron patron in Welcome(group))
            {
                // En file à la porte, puis chacun gagne sa place.
                if (group.FromRooms)
                {
                    patron.View.SnapTo(_hall.PlacePosition("stairs_top"));
                }
                else
                {
                    patron.View.SnapTo(_hall.PlacePosition("door") + new Vector3((patron.Index % 2 * 0.7f) - 0.35f, 0f, 0.1f));
                }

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
                    GoHome(patron, upstairs: group.Activity == HallActivity.GoingUp);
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
    }

    private List<Patron> Welcome(HallGroup group)
    {
        bool local = group.IsLocal && _locals.Count > 0;
        List<UnitVisualResource> looks = (local ? _locals : _looks).ToList();
        _random.Shuffle(looks);
        // Seul dans un coin, capuche baissée sur les yeux. Au bar, on en croise un de temps en temps.
        bool hooded = !local && _hall.Ware.Loners.Count > 0 && (group.Kind == SeatKind.Corner || (group.Size == 1 && _random.Next(0, 100) < 25));
        var patrons = new List<Patron>();
        for (int i = 0; i < group.Size; i++)
        {
            UnitVisualResource look = hooded ? _hall.Ware.Loners[(group.Id + i) % _hall.Ware.Loners.Count] : looks[i % looks.Count];
            UnitView view = UnitView.Create(local ? DressLocal(look) : Dress(look, recolor: !hooded), $"Patron{group.Id}_{i}");
            AddChild(view);
            view.DimGlow(0.12f);
            patrons.Add(MakePatron(view, look.Weapon, look.Scale, group, i));
        }

        // Une chope pleine devant la place de ceux qui ne sont pas revenus.
        for (int i = group.Size; group.Table >= 0 && i < Math.Min(_hall.Seating[group.Table].Seats, group.Size + group.Missing); i++)
        {
            if (_hall.Ware.Dishes.TryGetValue("mug_full", out PackedScene? full))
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

    private Patron MakePatron(UnitView view, HeldItemResource? weapon, float scale, HallGroup group, int index)
    {
        bool standing = group.Table < 0;
        return new Patron
        {
            View = view,
            Weapon = weapon,
            Scale = scale,
            Sombre = group.IsSombre || group.Kind == SeatKind.Corner,
            Group = group.Id,
            Index = index,
            Kind = group.Kind,
            Local = group.IsLocal,
            TableIndex = group.Table,
            Seat = standing ? _hall.PlacePosition($"browse_{group.Spot + 1}") : _hall.Seating[group.Table].Seat(index),
            Table = standing ? _hall.PlacePosition($"browse_{group.Spot + 1}") + Vector3.Forward : _hall.Seating[group.Table].Facing(index),
        };
    }

    private Patron SeatFor(Patron patron, HallGroup group) => MakePatron(patron.View, patron.Weapon, patron.Scale, group, patron.Index);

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

    /// <summary>Les gens du pays : mêmes habits de tous les jours, mais chacun ses couleurs et sa tête.</summary>
    private UnitVisualResource DressLocal(UnitVisualResource look)
    {
        UnitVisualResource dressed = Dress(look, recolor: false);
        Color main = Cloth[_random.Next(0, Cloth.Length)];
        Color other = Cloth[_random.Next(0, Cloth.Length)];
        Color skin = Skins[_random.Next(0, Skins.Length)];
        Color hair = Hair[_random.Next(0, Hair.Length)];
        var colors = new Godot.Collections.Dictionary<string, Color>();
        for (int i = 0; i < ClothMaterials.Length; i++)
        {
            colors[ClothMaterials[i]] = i % 2 == 0 ? main : other;
        }

        foreach (string name in SkinMaterials)
        {
            colors[name] = skin;
        }

        foreach (string name in HairMaterials)
        {
            colors[name] = hair;
        }

        dressed.MaterialColors = colors;
        return dressed;
    }

    // ───────────────────────────── Armes ─────────────────────────────

    /// <summary>Rien à déposer, ou pas envie : celui du fond garde sa lame près de lui, et au bar on ne fait que passer.</summary>
    private static bool KeepsWeapon(Patron patron) => patron.Weapon?.Model is null || patron.Kind != SeatKind.Table;

    private void PutOnRack(Patron patron, int slot)
    {
        patron.RackSlot = slot;
        patron.View.SetHeldItems(Enumerable.Empty<HeldItemResource>());
        _hall.Rack!.Put(slot, patron.Weapon!.Model!, patron.Scale);
    }

    /// <summary>Il reprend son arme : au râtelier, ou sous son banc.</summary>
    private void TakeBackWeapon(Patron patron)
    {
        _hall.Rack?.Take(patron.RackSlot);
        patron.RackSlot = -1;
        patron.Laid?.QueueFree();
        patron.Laid = null;
        patron.View.SetHeldItems(patron.Weapon is { } weapon ? new[] { weapon } : Enumerable.Empty<HeldItemResource>());
    }

    private void Sit(Patron patron)
    {
        patron.Seated = true;
        // L'arme se pose avant de s'asseoir : à table, elle passerait au travers du banc.
        patron.View.SetHeldItems(Enumerable.Empty<HeldItemResource>());
        if (patron.RackSlot < 0 && patron.Laid is null && patron.Weapon?.Model is { } blade && patron.Kind != SeatKind.Stool)
        {
            Vector3 under = patron.Seat.Lerp(patron.Table, 0.62f);
            patron.Laid = WeaponRack.Lay(this, blade, patron.Scale, under, (patron.Table - patron.Seat).Cross(Vector3.Up));
        }

        int mood = _random.Next(0, 100);
        patron.Posture = patron.Kind switch
        {
            SeatKind.Stool => "Stool_Idle",
            // Au fond de la salle : on rumine, ou on a déjà trop bu.
            SeatKind.Corner => mood < 70 ? "Sit_Brood" : mood < 85 ? "Sit_Doze" : "Sit_Idle",
            _ => patron.Sombre && mood < 60 ? "Sit_Brood" : mood >= 95 ? "Sit_Doze" : "Sit_Idle",
        };
        patron.View.Posture = patron.Posture;
        List<Patron> around = _patrons.Where(p => p.Group == patron.Group).ToList();
        Belonging thing = TableTalk.Unpack(_random, around.Count, around.Any(p => p.Thing == Belonging.Dice));
        PutAside(patron, thing);
    }

    /// <summary>Pose ses affaires à côté de lui ; ce sont elles qui décident de ses passe-temps.</summary>
    private void PutAside(Patron patron, Belonging thing)
    {
        patron.Aside?.QueueFree();
        patron.Aside = null;
        patron.Thing = Belonging.None;
        if (thing != Belonging.None && _hall.Ware.Belongings.TryGetValue(thing.ToString(), out PackedScene? model))
        {
            var aside = model.Instantiate<Node3D>();
            AddChild(aside);
            aside.GlobalPosition = _hall.Seating[patron.TableIndex].AsideAt(patron.Index);
            aside.LookAt(patron.Seat with { Y = aside.GlobalPosition.Y }, useModelFront: true);
            patron.Aside = aside;
            patron.Thing = thing;
        }
    }

    private void Stand(Patron patron)
    {
        PutBack(patron);
        patron.Seated = false;
        patron.Gestures++;
        patron.View.Gaze = null;
        patron.Aside?.QueueFree();
        patron.Aside = null;
        patron.Thing = Belonging.None;
        patron.View.Posture = null;
        if (patron.RackSlot < 0)
        {
            TakeBackWeapon(patron);
        }
    }

    private async void TakeSeat(Patron patron, HallGroup group)
    {
        await ToSignal(GetTree().CreateTimer(0.01 + (patron.Index * 0.55)), SceneTreeTimer.SignalName.Timeout);
        if (!IsInstanceValid(patron.View) || patron.Going)
        {
            return;
        }

        if (!KeepsWeapon(patron) && patron.RackSlot < 0 && _hall.Rack?.Reserve() is >= 0 and var slot)
        {
            patron.RackSlot = slot;
            await patron.View.MoveAlong(FromStairs(patron, _hall.Rack.Front(slot)), WalkSpeed);
            if (patron.Going || !_patrons.Contains(patron))
            {
                return;
            }

            patron.View.FaceTowards(_hall.Rack.At(slot));
            await patron.View.PlayAction("Interact", 0.5f);
            if (patron.Going || !_patrons.Contains(patron))
            {
                return;
            }

            PutOnRack(patron, slot);
            Game.Instance.Audio.PlayAt(Sfx.Equip, _hall.Rack.At(slot), -8f, 0.9f);
        }

        await patron.View.MoveAlong(FromStairs(patron, patron.Seat), WalkSpeed);
        if (patron.Going || !_patrons.Contains(patron))
        {
            return;
        }

        patron.View.FaceTowards(patron.Table);
        Sit(patron);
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
        patron.View.FaceTowards(_hall.BoardAt ?? _hall.GlobalPosition);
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

    /// <summary>Chemin vers un point de la salle ; celui qui descend de sa chambre passe d'abord par le bas des marches.</summary>
    private IReadOnlyList<Vector3> FromStairs(Patron patron, Vector3 to)
    {
        Vector3 from = patron.View.GlobalPosition;
        if (from.Y < _hall.GlobalPosition.Y + 0.5f)
        {
            return _hall.PathBetween(from, to);
        }

        Vector3 foot = _hall.PlacePosition("stairs");
        return _hall.PathBetween(foot, to).Prepend(foot).ToList();
    }

    private async void GoHome(Patron patron, bool upstairs)
    {
        if (patron.RackSlot >= 0)
        {
            await patron.View.MoveAlong(_hall.PathBetween(patron.View.GlobalPosition, _hall.Rack!.Front(patron.RackSlot)), WalkSpeed);
            if (!_patrons.Contains(patron))
            {
                return;
            }

            patron.View.FaceTowards(_hall.Rack.At(patron.RackSlot));
            await patron.View.PlayAction("Interact", 0.5f);
            if (!_patrons.Contains(patron))
            {
                return;
            }

            TakeBackWeapon(patron);
        }

        if (upstairs)
        {
            // Une chambre là-haut : on monte, une marche après l'autre.
            Vector3 foot = _hall.PlacePosition("stairs");
            await patron.View.MoveAlong(_hall.PathBetween(patron.View.GlobalPosition, foot), WalkSpeed);
            await patron.View.MoveAlong(new[] { _hall.PlacePosition("stairs_top") }, WalkSpeed * 0.7f);
            Remove(patron);
            return;
        }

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
            patron.Laid?.QueueFree();
            _hall.Rack?.Take(patron.RackSlot);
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
}
