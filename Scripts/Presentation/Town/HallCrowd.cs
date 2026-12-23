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

    // Des gens différents avec les mêmes corps : cheveux et étoffes changent.
    private static readonly Color[] Hair = { new(0.20f, 0.13f, 0.09f), new(0.09f, 0.08f, 0.09f), new(0.48f, 0.34f, 0.18f), new(0.50f, 0.22f, 0.12f), new(0.50f, 0.49f, 0.47f) };
    private static readonly Color[] Cloth = { new(0.42f, 0.20f, 0.17f), new(0.20f, 0.29f, 0.24f), new(0.21f, 0.25f, 0.37f), new(0.41f, 0.32f, 0.19f), new(0.31f, 0.24f, 0.36f), new(0.29f, 0.28f, 0.28f) };
    private static readonly string[] HairMaterials = { "cheveux_bruns", "cheveux_roux", "cheveux_argent" };
    private static readonly string[] ClothMaterials = { "vert_sombre", "marine", "bordeaux", "violet_sombre", "tunique", "fourrure" };

    /// <summary>Hauteur du plateau des tables.</summary>
    private const float TableTop = 0.86f;

    private readonly List<Patron> _patrons = new();
    private readonly List<(int Group, Node3D Mug)> _fullMugs = new();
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

        public required HeldItemResource? Weapon { get; init; }

        /// <summary>De retour d'une quête ratée : on boit en silence.</summary>
        public required bool Sombre { get; init; }

        public double NextGestureAt { get; set; }

        public bool Seated { get; set; }
    }

    /// <summary>Un groupe (de tant de personnes) vient d'arracher un papier au tableau.</summary>
    public event Action<int>? PaperTaken;

    public int Seated => _patrons.Count(p => p.Seated);

    public int Count => _patrons.Count;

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
        _life = new HallLife(hall.Tables.Select(t => t.GetMeta("seats", 2).AsInt32()).ToList(), _random);
    }

    /// <summary>La salle telle qu'on la trouve en entrant : déjà pleine de vie.</summary>
    public void Enter(double now, double hour)
    {
        Clear();
        if (_life is null || _looks.Count == 0)
        {
            return;
        }

        _life.Settle(now, hour);
        foreach (HallGroup group in _life.Groups)
        {
            foreach (Patron patron in Welcome(group))
            {
                patron.View.SnapTo(patron.Seat);
                patron.View.FaceNow(patron.Table);
                Sit(patron, now);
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
    }

    public void Tick(double now, double hour)
    {
        if (_life is null || _looks.Count == 0)
        {
            return;
        }

        (IReadOnlyList<HallGroup> arrived, IReadOnlyList<HallGroup> changed, IReadOnlyList<HallGroup> gone) = _life.Tick(now, hour);
        foreach (HallGroup group in arrived)
        {
            foreach (Patron patron in Welcome(group))
            {
                // En file à la porte, puis chacun gagne sa place.
                patron.View.SnapTo(_hall.PlacePosition("door") + new Vector3((patron.Index % 2 * 0.7f) - 0.35f, 0f, 0.1f));
                patron.View.FaceNow(_hall.GlobalPosition);
                TakeSeat(patron, now);
            }
        }

        foreach (HallGroup group in changed)
        {
            foreach (Patron patron in _patrons.Where(p => p.Group == group.Id).ToList())
            {
                if (group.Activity == HallActivity.AtBoard)
                {
                    GoToBoard(patron);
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
        Node3D table = _hall.Tables[group.Table];
        bool wide = table.GetMeta("seats", 2).AsInt32() > 2;
        // On commence par les places face à face : deux amis ne s'assoient pas côte à côte, dos à la salle.
        float x = wide ? 0.62f : 0f;
        Vector3[] seats = { new(-x, 0f, 0.86f), new(-x, 0f, -0.86f), new(x, 0f, 0.86f), new(x, 0f, -0.86f) };
        List<UnitVisualResource> looks = _looks.ToList();
        _random.Shuffle(looks);
        var patrons = new List<Patron>();
        for (int i = 0; i < group.Size; i++)
        {
            UnitView view = UnitView.Create(Dress(looks[i % looks.Count]), $"Patron{group.Id}_{i}");
            AddChild(view);
            view.DimGlow(0.12f);
            Vector3 seat = table.ToGlobal(seats[i]);
            patrons.Add(new Patron { View = view, Weapon = looks[i % looks.Count].Weapon, Sombre = group.IsSombre, Group = group.Id, Index = i, Seat = seat, Table = table.ToGlobal(new Vector3(seats[i].X, 0f, 0f)) });
        }

        // Une chope pleine devant la place de ceux qui ne sont pas revenus.
        for (int i = group.Size; i < Math.Min(seats.Length, group.Size + group.Missing); i++)
        {
            if (_hall.Mug.Instantiate<Node3D>() is { } mug)
            {
                table.AddChild(mug);
                mug.Position = new Vector3(seats[i].X, TableTop, seats[i].Z * 0.36f);
                _fullMugs.Add((group.Id, mug));
            }
        }

        _patrons.AddRange(patrons);
        return patrons;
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

        foreach (Patron patron in Welcome(group))
        {
            if (alreadySeated)
            {
                patron.View.SnapTo(patron.Seat);
                patron.View.FaceNow(patron.Table);
                Sit(patron, now);
            }
            else
            {
                patron.View.SnapTo(_hall.PlacePosition("door") + new Vector3((patron.Index % 2 * 0.7f) - 0.35f, 0f, 0.1f));
                TakeSeat(patron, now);
            }
        }
    }

    private UnitVisualResource Dress(UnitVisualResource look)
    {
        var dressed = (UnitVisualResource)look.Duplicate();
        dressed.Scale = look.Scale * _random.Next(95, 104) / 100f;
        Color hair = Hair[_random.Next(0, Hair.Length)];
        Color cloth = Cloth[_random.Next(0, Cloth.Length)];
        var colors = new Godot.Collections.Dictionary<string, Color>();
        foreach (string name in HairMaterials)
        {
            colors[name] = hair;
        }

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
        patron.View.Posture = "Sit_Idle";
        patron.View.Hold(_hall.Mug);
        patron.NextGestureAt = now + 1 + (_random.Next(0, 60) / 10.0);
    }

    private static void Stand(Patron patron)
    {
        patron.Seated = false;
        patron.View.Hold(null);
        patron.View.Posture = null;
        patron.View.SetHeldItems(patron.Weapon is { } weapon ? new[] { weapon } : Enumerable.Empty<HeldItemResource>());
    }

    private async void TakeSeat(Patron patron, double now)
    {
        ulong started = Time.GetTicksMsec();
        await ToSignal(GetTree().CreateTimer(patron.Index * 0.55), SceneTreeTimer.SignalName.Timeout);
        if (!IsInstanceValid(patron.View))
        {
            return;
        }

        await patron.View.MoveAlong(_hall.PathBetween(patron.View.GlobalPosition, patron.Seat), WalkSpeed);
        patron.View.FaceTowards(patron.Table);
        Sit(patron, now + ((Time.GetTicksMsec() - started) / 1000.0));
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

    /// <summary>Un geste à table. On trinque et on rit à plusieurs, avec un léger décalage.</summary>
    private void Gesture(Patron patron, double now)
    {
        if (patron.Sombre)
        {
            patron.NextGestureAt = now + 8 + (_random.Next(0, 90) / 10.0);
            _ = patron.View.PlayAction("Sit_Drink");
            return;
        }

        int roll = _random.Next(0, 100);
        string clip = roll < 34 ? "Sit_Drink" : roll < 72 ? "Sit_Talk" : roll < 88 ? "Sit_Laugh" : "Sit_Toast";
        bool together = clip is "Sit_Laugh" or "Sit_Toast";
        foreach (Patron friend in together ? _patrons.Where(p => p.Group == patron.Group && p.Seated) : new[] { patron })
        {
            friend.NextGestureAt = now + 5 + (_random.Next(0, 90) / 10.0);
            float wait = friend == patron ? 0f : _random.Next(5, 35) / 100f;
            GetTree().CreateTimer(wait + 0.01f).Timeout += () =>
            {
                if (IsInstanceValid(friend.View) && friend.Seated)
                {
                    _ = friend.View.PlayAction(clip);
                }
            };
        }

        if (clip == "Sit_Toast")
        {
            Game.Instance.Audio.Play(Sfx.Glass, -16f, 0.8f);
        }
    }
}
