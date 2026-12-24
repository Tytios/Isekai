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
public partial class TavernView : Node3D
{
    /// <summary>Profondeur de la salle : aucun relief du monde ne descend jusque-là.</summary>
    public const float Depth = -80f;

    /// <summary>Hauteur des lustres : la caméra reste dessous.</summary>
    private const float Ceiling = 3.3f;

    private readonly List<(OmniLight3D Light, float Energy, float Flicker)> _lights = new();
    private readonly List<StandardMaterial3D> _panes = new();
    private readonly FastNoiseLite _noise = new() { Frequency = 1f };
    private AudioStreamPlayer? _murmur;
    private AudioStreamPlayer? _fire;
    private List<SwingDoor> _doors = new();
    private double _time;
    private double _hour;

    /// <summary>Demi-largeur et demi-longueur de la salle, d'un mur à l'autre.</summary>
    [Export]
    public Vector2 HalfSize { get; set; } = new(10f, 7.5f);

    /// <summary>Les airs du barde, joués l'un après l'autre : chaque salle a les siens.</summary>
    [Export]
    public Godot.Collections.Array<AudioStream> Repertoire { get; set; } = new();

    /// <summary>L'air de la salle : pas de ciel, pas de brume, une ombre chaude.</summary>
    [Export]
    public Godot.Environment Air { get; set; } = null!;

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

    /// <summary>La marche du héros et ses interactions.</summary>
    public TownWalker Walker { get; } = new() { Name = "Walker" };

    public HallCrowd Crowd { get; private set; } = null!;

    public TownNavigator Navigator { get; private set; } = null!;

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

    /// <summary>Ce point est-il dans la salle (et non dans le monde, loin au-dessus) ?</summary>
    public static bool Holds(Vector3 world) => world.Y < Depth * 0.5f;

    /// <summary>Hauteur du sol sous un marcheur : le plancher, ou les marches de l'escalier des chambres.</summary>
    public float FloorAt(Vector3 world)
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
        _doors = GetNode("Doors").GetChildren().OfType<Node3D>().Select(d => new SwingDoor(d)).ToList();
        // Avant de lire les obstacles : tonneaux et râtelier en sont.
        Decor = TavernFurnisher.Furnish(this, DecorSet, DecorSeed);
        Rack = GetNodeOrNull("Furniture")?.GetChildren().OfType<Node3D>().Where(n => n.Name.ToString().StartsWith("Rack", StringComparison.Ordinal)).ToArray() is { Length: > 0 } racks ? new WeaponRack(racks) : null;
        // Les murs font 6 cm d'épaisseur vers l'intérieur ; on garde un peu de marge.
        var inner = new Vec2(HalfSize.X - 0.1f, HalfSize.Y - 0.1f);
        IEnumerable<TownObstacle> obstacles = TownLayout.Obstacles(this, trim: 0.02f);
        var hearth = GetNodeOrNull<Node3D>("Hearth");
        if (hearth is not null)
        {
            LightHearth(hearth);
            Vector3 a = ToLocal(hearth.ToGlobal(new Vector3(-0.75f, 0f, -1.7f)));
            Vector3 b = ToLocal(hearth.ToGlobal(new Vector3(0.55f, 0f, 1.7f)));
            obstacles = obstacles.Append(TownObstacle.Box(new Vec2(Mathf.Min(a.X, b.X), Mathf.Min(a.Z, b.Z)), new Vec2(Mathf.Max(a.X, b.X), Mathf.Max(a.Z, b.Z))));
        }

        Navigator = new TownNavigator(-inner, inner, obstacles, agentRadius: 0.32f, cellSize: 0.2f);
        Walker.SetUp(this, Navigator, TownLayout.Interactions(this, GetNode("Furniture")).Select(i => i.Interaction.Kind switch
        {
            TownInteractionKind.Leave => (i.Interaction, null),
            TownInteractionKind.ReadGroups => (i.Interaction, GetNodeOrNull<Node3D>("GroupBoard/Board")),
            _ => i,
        }));
        AddChild(Walker);
        Crowd = new HallCrowd { Name = "Crowd" };
        AddChild(Crowd);
        AddChild(Staff);
        AddChild(Bard);
        Bard.Finished += Crowd.Applaud;

        foreach (OmniLight3D light in GetNode("Lights").GetChildren().OfType<OmniLight3D>())
        {
            _lights.Add((light, light.LightEnergy, light.GetMeta("flicker", 0f).AsSingle()));
        }

        foreach (MeshInstance3D mesh in GetNode("Shell").FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>())
        {
            for (int i = 0; i < mesh.Mesh.GetSurfaceCount(); i++)
            {
                if (mesh.Mesh.SurfaceGetMaterial(i) is StandardMaterial3D { ResourceName: "vitre" } glass)
                {
                    var pane = (StandardMaterial3D)glass.Duplicate();
                    pane.EmissionEnabled = true;
                    mesh.SetSurfaceOverrideMaterial(i, pane);
                    _panes.Add(pane);
                }
            }
        }

        _murmur = Loop("hall_crowd_1", -80f);
        _fire = Loop("hall_fire_1", -26f);
        Visible = false;
        ProcessMode = ProcessModeEnum.Disabled;
    }

    /// <summary>Trois flammes dans l'âtre ; le nœud donne sa place, les bûches vont le long de son axe Z.</summary>
    private static void LightHearth(Node3D hearth)
    {
        foreach (float side in new[] { -0.4f, 0f, 0.4f })
        {
            CpuParticles3D flames = LampView.Flames(0.16f, 1.6f);
            hearth.AddChild(flames);
            // La salle est plus exposée que le dehors : sans cela, le feu serait blanc.
            flames.Color = new Color(0.55f, 0.20f, 0.08f);
            flames.Position = new Vector3(0f, 0f, side);
        }
    }

    /// <summary>Le héros pousse la porte.</summary>
    public void Enter(UnitView hero, TacticalCamera rig, Camera3D camera, double now, double hour)
    {
        Visible = true;
        ProcessMode = ProcessModeEnum.Inherit;
        hero.SnapTo(PlacePosition("hero"));
        hero.FaceNow(hero.GlobalPosition + (GlobalBasis * Vector3.Forward));
        camera.Environment = Air;
        rig.RestoreYaw(0f);
        rig.SnapTo(hero.GlobalPosition);
        Crowd.Enter(now, hour);
        Staff.Enter();
        Bard.Enter();
        Walker.Enter(hero, rig, camera);
        _murmur?.Play();
        _fire?.Play();
    }

    /// <summary>Le héros sort : la salle s'endort.</summary>
    public virtual void Leave(Camera3D camera)
    {
        Walker.Leave();
        Staff.Leave();
        Bard.Leave();
        Crowd.Clear();
        camera.Environment = null;
        _murmur?.Stop();
        _fire?.Stop();
        Visible = false;
        ProcessMode = ProcessModeEnum.Disabled;
    }

    /// <summary>Lumière du jour aux fenêtres, rumeur selon le monde attablé.</summary>
    /// <param name="hour">Heure du monde (0 à 24).</param>
    /// <param name="darkness">Obscurité dehors, de 0 à 1.</param>
    public void SetHour(double hour, float darkness)
    {
        _hour = hour;
        bool warm = hour is < 8 or > 17;
        Color day = warm ? new Color(1f, 0.66f, 0.42f) : new Color(0.72f, 0.84f, 1f);
        foreach (StandardMaterial3D pane in _panes)
        {
            pane.Emission = day.Lerp(new Color(0.10f, 0.16f, 0.34f), darkness);
            pane.EmissionEnergyMultiplier = Mathf.Lerp(1.5f, 0.35f, darkness);
        }

        Air.AmbientLightColor = new Color(0.62f, 0.47f, 0.36f).Lerp(new Color(0.60f, 0.58f, 0.58f), (1f - darkness) * 0.6f);
        Air.AmbientLightEnergy = Mathf.Lerp(1.35f, 1.05f, darkness);
        if (_murmur is not null)
        {
            float crowd = Mathf.Clamp(Crowd.Seated / 28f, 0f, 1f);
            _murmur.VolumeDb = Mathf.Lerp(_murmur.VolumeDb, crowd <= 0f ? -60f : Mathf.Lerp(-30f, -17f, crowd), 0.05f);
        }
    }

    public override void _Process(double delta)
    {
        _time += delta;
        for (int i = 0; i < _lights.Count; i++)
        {
            (OmniLight3D light, float energy, float flicker) = _lights[i];
            light.LightEnergy = energy * (1f + (flicker * _noise.GetNoise2D((float)_time * 5f, i * 40f)));
        }

        List<Vector3> walkers = Crowd.Walkers.ToList();
        foreach (SwingDoor door in _doors)
        {
            door.Tick(walkers, (float)delta);
        }

        Bard.Tick(delta, _hour);
    }

    /// <summary>Ce point est-il dans la salle elle-même (et non dans les cuisines) ?</summary>
    public bool InRoom(Vector3 world)
    {
        Vector3 at = ToLocal(world);
        return Holds(world) && Mathf.Abs(at.X) < HalfSize.X && Mathf.Abs(at.Z) < HalfSize.Y;
    }

    /// <summary>Ce point est-il dans cette salle ou ses cuisines (et non dans une autre salle) ?</summary>
    public bool Near(Vector3 world)
    {
        Vector3 at = ToLocal(world);
        return Holds(world) && Mathf.Abs(at.X) < HalfSize.X + 6f && Mathf.Abs(at.Z) < HalfSize.Y + 6f;
    }

    /// <summary>Hors de la salle : la caméra se rapproche. La hauteur, elle, se règle dans <see cref="Confine"/>.</summary>
    public bool IsWall(Vector3 world)
    {
        Vector3 at = ToLocal(world);
        return Mathf.Abs(at.X) > HalfSize.X - 0.5f || Mathf.Abs(at.Z) > HalfSize.Y - 0.5f;
    }

    /// <summary>Ramène un point dans la salle, sous les lustres.</summary>
    public Vector3 Confine(Vector3 world)
    {
        Vector3 at = ToLocal(world);
        return ToGlobal(new Vector3(Mathf.Clamp(at.X, -HalfSize.X + 0.45f, HalfSize.X - 0.45f), Mathf.Min(at.Y, Ceiling), Mathf.Clamp(at.Z, -HalfSize.Y + 0.45f, HalfSize.Y - 0.45f)));
    }

    /// <summary>Position (dans le monde) d'un lieu de la salle.</summary>
    public Vector3 PlacePosition(string place) => GetNode<Node3D>($"Places/{place}").GlobalPosition;

    /// <summary>Où se tient un habitant : à son poste, ou près de l'âtre comme tout le monde.</summary>
    /// <param name="post">Son poste (nœud de <c>Places</c>), vide s'il n'est que client.</param>
    /// <param name="index">Rang parmi les habitants.</param>
    public Vector3 PostOf(string post, int index) => PlacePosition(post.Length > 0 ? post : $"guest_{(index % 2) + 1}");

    /// <summary>
    /// Chemin à pied entre deux points de la salle. L'arrivée peut être une place que la marche
    /// n'atteint pas (banc, derrière un comptoir) : on va au plus près, puis on s'y glisse.
    /// </summary>
    public IReadOnlyList<Vector3> PathBetween(Vector3 from, Vector3 to)
        => (Navigator.FindPath(Flat(from), Flat(to)) ?? Array.Empty<Vec2>())
            .Select(p => ToGlobal(new Vector3(p.X, 0f, p.Y)))
            .Append(to)
            .ToList();

    /// <summary>
    /// Pareil, pour qui part de derrière le comptoir ou y retourne : on en fait le tour (lieu
    /// <c>bar_gate</c>) au lieu de passer à travers.
    /// </summary>
    public IReadOnlyList<Vector3> PathAroundBar(Vector3 from, Vector3 to)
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

    /// <summary>Position au sol, dans le repère de la salle.</summary>
    public Vec2 Flat(Vector3 world)
    {
        Vector3 at = ToLocal(world);
        return new Vec2(at.X, at.Z);
    }

    private AudioStreamPlayer? Loop(string file, float volumeDb)
    {
        if (GD.Load<AudioStream>($"res://Assets/Sfx/Field/{file}.ogg") is not AudioStreamOggVorbis stream)
        {
            return null;
        }

        stream.Loop = true;
        var player = new AudioStreamPlayer { Stream = stream, VolumeDb = volumeDb, Bus = AudioService.EffectsBus };
        AddChild(player);
        return player;
    }
}
