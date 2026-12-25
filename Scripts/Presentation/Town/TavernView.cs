using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.Cameras;
using Isekai.Presentation.World;
using Isekai.Simulation.Town;
using Vec2 = System.Numerics.Vector2;

namespace Isekai.Presentation.Town;

/// <summary>
/// Une salle où l'on boit (notes de conception §10.5) : posée loin sous le monde, avec son air, ses
/// feux, sa rumeur, ses tablées (<see cref="HallCrowd"/>), son service (<see cref="HallStaff"/>) et son
/// barde (<see cref="HallBard"/>). Le hall de la guilde en est une, avec ses tableaux en plus
/// (<see cref="GuildHallView"/>).
/// </summary>
/// <remarks>
/// Tout l'agencement vient de la scène (modèle : <c>Scenes/Town/GuildHall.tscn</c>) : mobilier, tables
/// (métadonnées <c>seats</c> et <c>shape</c>), portes, lumières (métadonnée <c>flicker</c>), lieux,
/// interactions, emplacements du décor. Une nouvelle taverne est une ressource (<see cref="TavernResource"/>),
/// au besoin une nouvelle scène, jamais du nouveau code.
/// </remarks>
public partial class TavernView : RoomView
{
    private AudioStreamPlayer? _murmur;
    private double _hour;

    /// <summary>Les airs du barde, joués l'un après l'autre : chaque salle a les siens.</summary>
    [Export]
    public Godot.Collections.Array<AudioStream> Repertoire { get; set; } = new();

    /// <summary>Vaisselle et objets tenus en main, communs à toutes les salles.</summary>
    [Export]
    public TavernWareResource Ware { get; set; } = null!;

    /// <summary>Ce que les murs peuvent porter.</summary>
    [Export]
    public DecorSetResource? DecorSet { get; set; }

    /// <summary>Graine du décor : chaque taverne a le sien, et le garde.</summary>
    [Export]
    public int DecorSeed { get; set; } = 1;

    /// <summary>Le décor tiré : emplacement → objet.</summary>
    public IReadOnlyDictionary<string, string> Decor { get; private set; } = new Dictionary<string, string>();

    /// <summary>Où déposer son arme en entrant, s'il y a de quoi.</summary>
    public WeaponRack? Rack { get; private set; }

    /// <summary>Un escalier mène-t-il à des chambres ?</summary>
    public bool HasRooms => HasNode("Places/stairs");

    public HallCrowd Crowd { get; private set; } = null!;

    /// <summary>Serveuses et tavernier.</summary>
    public HallStaff Staff { get; } = new() { Name = "Staff" };

    /// <summary>Le barde, d'où vient la musique.</summary>
    public HallBard Bard { get; } = new() { Name = "Bard" };

    /// <summary>Le tableau de quêtes, s'il y en a un : les groupes y passent avant de partir.</summary>
    public virtual Vector3? BoardAt => null;

    /// <summary>Tables et tabourets de la salle.</summary>
    public IReadOnlyList<HallTable> Seating { get; private set; } = Array.Empty<HallTable>();

    /// <summary>Places debout devant les annonces.</summary>
    public int BrowseSpots { get; private set; }

    /// <summary>Hauteur du sol sous un marcheur : le plancher, ou les marches de l'escalier des chambres.</summary>
    public override float FloorAt(Vector3 world)
    {
        if (!HasRooms)
        {
            return GlobalPosition.Y;
        }

        Vector3 foot = PlacePosition("stairs");
        Vector3 top = PlacePosition("stairs_top");
        if (Mathf.Abs(world.Z - top.Z) > 0.75f)
        {
            return GlobalPosition.Y;
        }

        // La première marche est à un pas du point d'arrivée.
        float climbed = Mathf.Clamp((foot.X - 0.5f - world.X) / (foot.X - 0.5f - top.X), 0f, 1f);
        return Mathf.Lerp(foot.Y, top.Y, climbed);
    }

    public override void _Ready()
    {
        Seating = GetNode("Tables").GetChildren().OfType<Node3D>().Select(t => new HallTable(t)).ToList();
        BrowseSpots = GetNode("Places").GetChildren().Count(p => p.Name.ToString().StartsWith("browse_", StringComparison.Ordinal));
        // Avant de lire les obstacles : tonneaux et râtelier en sont.
        Decor = TavernFurnisher.Furnish(this, DecorSet, DecorSeed);
        Rack = GetNodeOrNull("Furniture")?.GetChildren().OfType<Node3D>().Where(n => n.Name.ToString().StartsWith("Rack", StringComparison.Ordinal)).ToArray() is { Length: > 0 } racks ? new WeaponRack(racks) : null;
        base._Ready();
        Crowd = new HallCrowd { Name = "Crowd" };
        AddChild(Crowd);
        AddChild(Staff);
        AddChild(Bard);
        Bard.Finished += Crowd.Applaud;
        _murmur = Loop("hall_crowd_1", -80f);
    }

    /// <summary>La grande cheminée fait partie des murs : son emprise se compte à part.</summary>
    protected override IEnumerable<TownObstacle> Obstacles()
    {
        IEnumerable<TownObstacle> obstacles = base.Obstacles();
        if (GetNodeOrNull<Node3D>("Hearth") is { } hearth)
        {
            Vector3 a = ToLocal(hearth.ToGlobal(new Vector3(-0.75f, 0f, -1.7f)));
            Vector3 b = ToLocal(hearth.ToGlobal(new Vector3(0.55f, 0f, 1.7f)));
            obstacles = obstacles.Append(TownObstacle.Box(new Vec2(Mathf.Min(a.X, b.X), Mathf.Min(a.Z, b.Z)), new Vec2(Mathf.Max(a.X, b.X), Mathf.Max(a.Z, b.Z))));
        }

        return obstacles;
    }

    protected override Node3D? Outlined(TownInteraction interaction, Node3D? nearest)
        => interaction.Kind == TownInteractionKind.ReadGroups ? GetNodeOrNull<Node3D>("GroupBoard/Board") : base.Outlined(interaction, nearest);

    /// <summary>Le héros pousse la porte.</summary>
    public override void Enter(UnitView hero, TacticalCamera rig, Camera3D camera, double now, double hour)
    {
        base.Enter(hero, rig, camera, now, hour);
        Crowd.Enter(now, hour);
        Staff.Enter();
        Bard.Enter();
        _murmur?.Play();
    }

    /// <summary>Le héros sort : la salle s'endort.</summary>
    public override void Leave(Camera3D camera)
    {
        Staff.Leave();
        Bard.Leave();
        Crowd.Clear();
        _murmur?.Stop();
        base.Leave(camera);
    }

    /// <summary>Lumière du jour aux fenêtres, rumeur selon le monde attablé.</summary>
    /// <param name="hour">Heure du monde (0 à 24).</param>
    /// <param name="darkness">Obscurité dehors, de 0 à 1.</param>
    public override void SetHour(double hour, float darkness)
    {
        base.SetHour(hour, darkness);
        _hour = hour;
        if (_murmur is not null)
        {
            float crowd = Mathf.Clamp(Crowd.Seated / 28f, 0f, 1f);
            _murmur.VolumeDb = Mathf.Lerp(_murmur.VolumeDb, crowd <= 0f ? -60f : Mathf.Lerp(-30f, -17f, crowd), 0.05f);
        }
    }

    protected override IEnumerable<Vector3> Walkers => Crowd.Walkers;

    public override void _Process(double delta)
    {
        base._Process(delta);
        Bard.Tick(delta, _hour);
    }

    /// <summary>Où se tient un habitant : à son poste, ou près de l'âtre comme tout le monde.</summary>
    /// <param name="post">Son poste (nœud de <c>Places</c>), vide s'il n'est que client.</param>
    /// <param name="index">Rang parmi les habitants.</param>
    public Vector3 PostOf(string post, int index) => PlacePosition(post.Length > 0 ? post : $"guest_{(index % 2) + 1}");

    /// <summary>
    /// Pareil, pour qui part de derrière le comptoir ou y retourne : on en fait le tour (lieu
    /// <c>bar_gate</c>) au lieu de passer à travers.
    /// </summary>
    public override IReadOnlyList<Vector3> PathAroundBar(Vector3 from, Vector3 to)
    {
        if (GetNodeOrNull<Node3D>("Places/bar_gate") is not { } gate)
        {
            return PathBetween(from, to);
        }

        bool Behind(Vector3 at) => ToLocal(at).X < gate.Position.X + 0.3f && ToLocal(at).Z < gate.Position.Z && ToLocal(at).Z > PlaceLocal("barrel_1").Z - 1f;
        var path = new List<Vector3>();
        if (Behind(from))
        {
            path.Add(gate.GlobalPosition);
            from = gate.GlobalPosition;
        }

        if (Behind(to))
        {
            path.AddRange(PathBetween(from, gate.GlobalPosition));
            path.Add(to);
        }
        else
        {
            path.AddRange(PathBetween(from, to));
        }

        return path;
    }

    private Vector3 PlaceLocal(string place) => GetNode<Node3D>($"Places/{place}").Position;
}
