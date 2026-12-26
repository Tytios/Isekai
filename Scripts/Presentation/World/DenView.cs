using System.Collections.Generic;
using Godot;
using Isekai.Core;
using Isekai.Presentation.Town;
using Isekai.Simulation.Living;
using Vec2 = System.Numerics.Vector2;

namespace Isekai.Presentation.World;

/// <summary>
/// Un repaire de bandits, loin sous le monde : les morceaux du plan (<see cref="DenPlan"/>), ses objets, ses
/// torches et son air. On n'y décide rien : qui s'y trouve et ce qui s'y passe est dans
/// <c>WorldController.Den.cs</c>.
/// </summary>
public partial class DenView : Node3D
{
    private const string Modules = "res://Assets/Models/Generated/den/";
    private const string Furniture = "res://Assets/Models/Generated/hall/";
    private const string Goods = "res://Assets/Models/Generated/props/";

    /// <summary>Où se jouent les combats : assez loin pour qu'on ne voie pas les salles.</summary>
    private static readonly Vector3 Pit = new(160f, 0f, 0f);

    private readonly List<(OmniLight3D Light, float Energy)> _torches = new();
    private readonly FastNoiseLite _noise = new() { Frequency = 1f };
    private double _time;

    public DenPlan Plan { get; private set; } = null!;

    /// <summary>L'air du souterrain : pas de ciel, une ombre froide que les torches réchauffent.</summary>
    public Godot.Environment Air { get; } = new()
    {
        BackgroundMode = Godot.Environment.BGMode.Color,
        BackgroundColor = Dark,
        AmbientLightSource = Godot.Environment.AmbientSource.Color,
        AmbientLightColor = new Color(0.36f, 0.44f, 0.66f),
        AmbientLightEnergy = 1.1f,
        TonemapMode = Godot.Environment.ToneMapper.Agx,
        TonemapExposure = 1.25f,
        TonemapWhite = 6f,
        SsaoEnabled = true,
        SsaoRadius = 1.4f,
        SsaoIntensity = 2.6f,
        GlowEnabled = true,
        GlowIntensity = 0.6f,
        GlowBloom = 0.02f,
        GlowHdrThreshold = 1f,
        // Au-dessus des murs, la roche se perd dans le noir au lieu de s'arrêter net.
        FogEnabled = true,
        FogLightColor = Dark,
        FogDensity = 0.004f,
        FogHeightDensity = -0.42f,
        VolumetricFogLength = 48f,
        VolumetricFogDensity = 0.010f,
        VolumetricFogAnisotropy = 0.35f,
        VolumetricFogAmbientInject = 0.03f,
    };

    private static readonly Color Dark = new(0.010f, 0.013f, 0.024f);

    private static readonly Color Embers = new(1f, 0.58f, 0.30f);

    private readonly List<(Vec2 At, Node3D Node)> _placed = new();

    public Node3D? Chest { get; private set; }

    /// <summary>L'objet posé à cet endroit du plan.</summary>
    public Node3D? PropAt(Vec2 at) => _placed.Find(p => Vec2.Distance(p.At, at) < 0.05f).Node;

    /// <summary>Le sol de la carte de combat.</summary>
    public Vector3 Arena => GlobalPosition + Pit;

    /// <summary>Lumière : le feu des vivants, ou les lampes froides de ceux qui n'en ont plus besoin.</summary>
    private Color _glow = new(1f, 0.66f, 0.36f);

    public override void _ExitTree() => Game.Instance.Settings.QualityChanged -= ApplyQuality;

    private void ApplyQuality() => GraphicsProfile.Apply(Air, Game.Instance.Settings.Quality, bounce: true, mist: true);

    public static DenView Create(DenPlan plan, Vector3 under, DenStyle style = DenStyle.Bandits)
    {
        var view = new DenView { Name = "Den", Plan = plan };
        view._glow = style switch
        {
            DenStyle.Garrison => new Color(0.45f, 0.72f, 1f),
            DenStyle.Nest => new Color(0.72f, 0.86f, 0.62f),
            _ => view._glow,
        };
        view.Position = new Vector3(under.X, TavernView.Depth, under.Z);
        // Le peu de jour qui tombe est froid ; le sol, lui, renvoie la couleur des feux.
        GraphicsProfile.Hemisphere(view.Air, new Color(0.44f, 0.52f, 0.76f), view._glow.Lerp(new Color(0.18f, 0.16f, 0.20f), 0.72f), 0.55f);
        view.Air.VolumetricFogAlbedo = view._glow.Lerp(new Color(0.75f, 0.80f, 0.95f), 0.6f);
        // L'altitude de la brume se compte dans le monde, et l'on est loin dessous.
        view.Air.FogHeight = view.Position.Y + 2f;
        view.ApplyQuality();
        Game.Instance.Settings.QualityChanged += view.ApplyQuality;
        foreach (DenPiece piece in plan.Pieces)
        {
            view.Put(Modules + piece.Model + ".glb", piece.At, piece.Yaw);
        }

        foreach (DenProp prop in plan.Props)
        {
            if (prop.Model.Length > 0 && view.Put((prop.Model.StartsWith("den_", System.StringComparison.Ordinal) || prop.Model.StartsWith("vault_", System.StringComparison.Ordinal) ? Modules : prop.Model.StartsWith("hall_", System.StringComparison.Ordinal) ? Furniture : Goods) + prop.Model + ".glb", prop.At, prop.Yaw) is { } node)
            {
                view._placed.Add((prop.At, node));
                if (prop.Model == "den_chest" && prop.At == plan.Chest)
                {
                    view.Chest = node;
                }
            }
        }

        view.Light(Vec2.Zero, 7.5f, 2.2f);
        foreach (DenRoom room in plan.Rooms)
        {
            view.Light(room.Center, room.Radius + 3.5f, room.Lair ? 3.4f : 2.9f);
        }

        foreach (DenNook nook in plan.Nooks)
        {
            // De loin, la lueur dit s'il y a quelqu'un : chaude près des braises, faible ailleurs.
            bool embers = nook.Side.Kind == DenSideKind.Rest;
            view.Light(embers ? nook.Spot : nook.Room.Center, 5.5f, embers ? 2.4f : 1.5f, embers ? 0.8f : 2.4f, embers ? Embers : null);
        }

        // La fosse de combat a ses propres feux.
        foreach ((float x, float z) in new[] { (-5f, -4f), (5f, -3f), (0f, 6f) })
        {
            view.Light(new Vec2(Pit.X + x, Pit.Z + z), 13f, 3.1f, 4.2f);
        }

        return view;
    }

    private Node3D? Put(string path, Vec2 at, float yaw)
    {
        if (GD.Load<PackedScene>(path)?.Instantiate() is not Node3D node)
        {
            Core.Log.Error("World", $"Modèle manquant : {path}");
            return null;
        }

        node.Position = new Vector3(at.X, 0f, at.Y);
        node.Rotation = new Vector3(0f, yaw, 0f);
        AddChild(node);
        return node;
    }

    private void Light(Vec2 at, float range, float energy, float height = 2.7f, Color? color = null)
    {
        var torch = new OmniLight3D
        {
            Position = new Vector3(at.X, height, at.Y),
            LightColor = color ?? _glow,
            LightEnergy = energy,
            OmniRange = range,
            OmniAttenuation = 0.9f,
            LightVolumetricFogEnergy = 0.8f,
            ShadowEnabled = _torches.Count is > 0 and < 5,
        };
        AddChild(torch);
        _torches.Add((torch, energy));
    }

    /// <summary>De quoi s'asseoir, pour qui se repose là.</summary>
    public void Seat(Vec2 at) => Put(Furniture + "hall_stool.glb", at, 0f);

    /// <summary>Un point du plan, dans le monde.</summary>
    public Vector3 At(Vec2 point) => GlobalPosition + new Vector3(point.X, 0f, point.Y);

    /// <summary>Un point du monde, sur le plan.</summary>
    public Vec2 On(Vector3 world) => new(world.X - GlobalPosition.X, world.Z - GlobalPosition.Z);

    public override void _Process(double delta)
    {
        _time += delta;
        for (int i = 0; i < _torches.Count; i++)
        {
            (OmniLight3D light, float energy) = _torches[i];
            light.LightEnergy = energy * (1f + (0.16f * _noise.GetNoise2D((float)_time * 5f, i * 40f)));
        }
    }
}
