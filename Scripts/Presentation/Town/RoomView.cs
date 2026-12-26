using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Presentation.Cameras;
using Isekai.Presentation.World;
using Isekai.Simulation.Town;
using Vec2 = System.Numerics.Vector2;

namespace Isekai.Presentation.Town;

/// <summary>
/// Un intérieur, posé loin sous le monde : son air, ses murs, ses feux, ses fenêtres selon l'heure, et la marche
/// du héros. Ce qu'on y trouve de plus est affaire de chaque lieu : une salle où l'on boit
/// (<see cref="TavernView"/>), une maison (<see cref="HouseView"/>).
/// </summary>
/// <remarks>
/// La scène donne tout : <c>Shell</c> (murs ; vitres = matière « vitre »), <c>Furniture</c>, <c>Lights</c>
/// (métadonnée <c>flicker</c>), <c>Places</c> (au moins <c>door</c> et <c>hero</c>), <c>Interactions</c>, et au
/// besoin <c>Doors</c> et <c>Hearth</c>.
/// </remarks>
public abstract partial class RoomView : Node3D
{
    /// <summary>Profondeur de la salle : aucun relief du monde ne descend jusque-là.</summary>
    public const float Depth = -80f;

    /// <summary>Hauteur des lustres : la caméra reste dessous.</summary>
    private const float Ceiling = 3.3f;

    private readonly List<(OmniLight3D Light, float Energy, float Flicker)> _lights = new();
    private readonly List<StandardMaterial3D> _panes = new();
    private readonly FastNoiseLite _noise = new() { Frequency = 1f };
    private AudioStreamPlayer? _fire;
    private List<SwingDoor> _doors = new();
    private double _time;

    /// <summary>Demi-largeur et demi-longueur de la salle, d'un mur à l'autre.</summary>
    [Export]
    public Vector2 HalfSize { get; set; } = new(10f, 7.5f);

    /// <summary>L'air de la salle : pas de ciel, pas de brume, une ombre chaude.</summary>
    [Export]
    public Godot.Environment Air { get; set; } = null!;

    /// <summary>La marche du héros et ses interactions.</summary>
    public TownWalker Walker { get; } = new() { Name = "Walker" };

    public TownNavigator Navigator { get; private set; } = null!;

    /// <summary>Ce point est-il dans la salle (et non dans le monde, loin au-dessus) ?</summary>
    public static bool Holds(Vector3 world) => world.Y < Depth * 0.5f;

    /// <summary>Hauteur du sol sous un marcheur.</summary>
    public virtual float FloorAt(Vector3 world) => GlobalPosition.Y;

    /// <summary>Ceux devant qui les portes s'ouvrent.</summary>
    protected virtual IEnumerable<Vector3> Walkers => Enumerable.Empty<Vector3>();

    public override void _Ready()
    {
        _doors = (GetNodeOrNull("Doors")?.GetChildren().OfType<Node3D>() ?? Enumerable.Empty<Node3D>()).Select(d => new SwingDoor(d)).ToList();
        if (GetNodeOrNull<Node3D>("Hearth") is { } hearth)
        {
            LightHearth(hearth);
        }

        // Les murs font 6 cm d'épaisseur vers l'intérieur ; on garde un peu de marge.
        var inner = new Vec2(HalfSize.X - 0.1f, HalfSize.Y - 0.1f);
        Navigator = new TownNavigator(-inner, inner, Obstacles(), agentRadius: 0.32f, cellSize: 0.2f);
        Walker.SetUp(this, Navigator, TownLayout.Interactions(this, GetNode("Furniture")).Select(i => (i.Interaction, Outlined(i.Interaction, i.Model))));
        AddChild(Walker);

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

        GraphicsProfile.Hemisphere(Air, new Color(0.46f, 0.46f, 0.54f), new Color(0.66f, 0.44f, 0.28f), 0.55f);
        ApplyQuality();
        Game.Instance.Settings.QualityChanged += ApplyQuality;
        _fire = Loop("hall_fire_1", -26f);
        Visible = false;
        ProcessMode = ProcessModeEnum.Disabled;
    }

    private void ApplyQuality() => GraphicsProfile.Apply(Air, Game.Instance.Settings.Quality, bounce: true, mist: false);

    public override void _ExitTree() => Game.Instance.Settings.QualityChanged -= ApplyQuality;

    /// <summary>Ce qui gêne la marche.</summary>
    protected virtual IEnumerable<TownObstacle> Obstacles() => TownLayout.Obstacles(this, trim: 0.02f);

    /// <summary>Le modèle à souligner pour une interaction fixe (la sortie n'en a pas).</summary>
    protected virtual Node3D? Outlined(TownInteraction interaction, Node3D? nearest) => interaction.Kind == TownInteractionKind.Leave ? null : nearest;

    /// <summary>Trois flammes dans l'âtre ; le nœud donne sa place, les bûches vont le long de son axe Z.</summary>
    private static void LightHearth(Node3D hearth)
    {
        // Un petit âtre (métadonnée « size ») a de petites flammes.
        float size = hearth.GetMeta("size", 1f).AsSingle();
        foreach (float side in new[] { -0.4f * size, 0f, 0.4f * size })
        {
            CpuParticles3D flames = LampView.Flames(0.16f * size, 1.6f * size);
            hearth.AddChild(flames);
            // La salle est plus exposée que le dehors : sans cela, le feu serait blanc.
            flames.Color = new Color(0.55f, 0.20f, 0.08f);
            flames.Position = new Vector3(0f, 0f, side);
        }
    }

    /// <summary>Le héros pousse la porte.</summary>
    public virtual void Enter(UnitView hero, TacticalCamera rig, Camera3D camera, double now, double hour)
    {
        Visible = true;
        ProcessMode = ProcessModeEnum.Inherit;
        hero.SnapTo(PlacePosition("hero"));
        hero.FaceNow(hero.GlobalPosition + (GlobalBasis * Vector3.Forward));
        camera.Environment = Air;
        rig.RestoreYaw(0f);
        rig.SnapTo(hero.GlobalPosition);
        Walker.Enter(hero, rig, camera);
        _fire?.Play();
    }

    /// <summary>Le héros sort : la pièce s'endort.</summary>
    public virtual void Leave(Camera3D camera)
    {
        Walker.Leave();
        camera.Environment = null;
        _fire?.Stop();
        Visible = false;
        ProcessMode = ProcessModeEnum.Disabled;
    }

    /// <summary>Lumière du jour aux fenêtres.</summary>
    /// <param name="hour">Heure du monde (0 à 24).</param>
    /// <param name="darkness">Obscurité dehors, de 0 à 1.</param>
    public virtual void SetHour(double hour, float darkness)
    {
        bool warm = hour is < 8 or > 17;
        Color day = warm ? new Color(1f, 0.66f, 0.42f) : new Color(0.72f, 0.84f, 1f);
        foreach (StandardMaterial3D pane in _panes)
        {
            pane.Emission = day.Lerp(new Color(0.10f, 0.16f, 0.34f), darkness);
            pane.EmissionEnergyMultiplier = Mathf.Lerp(1.5f, 0.35f, darkness);
        }

        Air.AmbientLightColor = new Color(0.62f, 0.47f, 0.36f).Lerp(new Color(0.60f, 0.58f, 0.58f), (1f - darkness) * 0.6f);
        Air.AmbientLightEnergy = Mathf.Lerp(1.35f, 1.05f, darkness);
    }

    public override void _Process(double delta)
    {
        _time += delta;
        for (int i = 0; i < _lights.Count; i++)
        {
            (OmniLight3D light, float energy, float flicker) = _lights[i];
            light.LightEnergy = energy * (1f + (flicker * _noise.GetNoise2D((float)_time * 5f, i * 40f)));
        }

        List<Vector3> walkers = _doors.Count > 0 ? Walkers.ToList() : new List<Vector3>();
        foreach (SwingDoor door in _doors)
        {
            door.Tick(walkers, (float)delta);
        }
    }

    /// <summary>Ce point est-il dans la salle elle-même ?</summary>
    public bool InRoom(Vector3 world)
    {
        Vector3 at = ToLocal(world);
        return Holds(world) && Mathf.Abs(at.X) < HalfSize.X && Mathf.Abs(at.Z) < HalfSize.Y;
    }

    /// <summary>Ce point est-il dans cette salle ou juste à côté (et non dans une autre salle) ?</summary>
    public bool Near(Vector3 world)
    {
        Vector3 at = ToLocal(world);
        return Holds(world) && Mathf.Abs(at.X) < HalfSize.X + 6f && Mathf.Abs(at.Z) < HalfSize.Y + 6f;
    }

    /// <summary>Hors de la salle : la caméra se rapproche. La hauteur, elle, se règle dans <see cref="Confine"/>.</summary>
    public virtual bool IsWall(Vector3 world)
    {
        Vector3 at = ToLocal(world);
        return Mathf.Abs(at.X) > HalfSize.X - 0.5f || Mathf.Abs(at.Z) > HalfSize.Y - 0.5f;
    }

    /// <summary>Ramène un point dans la salle, sous les lustres.</summary>
    public virtual Vector3 Confine(Vector3 world)
    {
        Vector3 at = ToLocal(world);
        return ToGlobal(new Vector3(Mathf.Clamp(at.X, -HalfSize.X + 0.45f, HalfSize.X - 0.45f), Mathf.Min(at.Y, Ceiling), Mathf.Clamp(at.Z, -HalfSize.Y + 0.45f, HalfSize.Y - 0.45f)));
    }

    /// <summary>Position (dans le monde) d'un lieu de la salle.</summary>
    public Vector3 PlacePosition(string place) => GetNode<Node3D>($"Places/{place}").GlobalPosition;

    /// <summary>
    /// Chemin à pied entre deux points de la salle. L'arrivée peut être une place que la marche
    /// n'atteint pas (banc, derrière un comptoir) : on va au plus près, puis on s'y glisse.
    /// </summary>
    public IReadOnlyList<Vector3> PathBetween(Vector3 from, Vector3 to)
        => (Navigator.FindPath(Flat(from), Flat(to)) ?? Array.Empty<Vec2>())
            .Select(p => ToGlobal(new Vector3(p.X, 0f, p.Y)))
            .Append(to)
            .ToList();

    /// <summary>Pareil, en faisant le tour de ce qui barre la pièce (un comptoir).</summary>
    public virtual IReadOnlyList<Vector3> PathAroundBar(Vector3 from, Vector3 to) => PathBetween(from, to);

    /// <summary>Position au sol, dans le repère de la salle.</summary>
    public Vec2 Flat(Vector3 world)
    {
        Vector3 at = ToLocal(world);
        return new Vec2(at.X, at.Z);
    }

    protected AudioStreamPlayer? Loop(string file, float volumeDb)
    {
        if (GD.Load<AudioStream>($"res://Assets/Sfx/Field/{file}.ogg") is not AudioStreamOggVorbis stream)
        {
            return null;
        }

        stream.Loop = true;
        var player = new AudioStreamPlayer { Stream = stream, VolumeDb = volumeDb, Bus = AudioService.AmbienceBus };
        AddChild(player);
        return player;
    }
}
