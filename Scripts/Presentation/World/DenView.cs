using System.Collections.Generic;
using System.Linq;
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
    private const string Village = "res://Assets/Models/Generated/village/";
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

    private static readonly Color Day = new(0.74f, 0.88f, 1f);

    private static readonly Color Embers = new(1f, 0.58f, 0.30f);

    private readonly List<(Vec2 At, Node3D Node)> _placed = new();

    /// <summary>Les braseros froids, chacun avec la salle qu'il éclairera.</summary>
    private readonly List<(Vec2 At, DenRoom Room)> _cold = new();
    private readonly List<DenRoom> _lit = new();

    /// <summary>D'aussi près, une lanterne montre qui est là.</summary>
    private const float LanternSight = 4.6f;

    /// <summary>On allume un brasero en passant à cette distance.</summary>
    private const float KindleReach = 2.8f;

    /// <summary>Personne n'a laissé de lampe : on ne voit que ce qu'on éclaire.</summary>
    public bool Dim { get; private set; }

    public Node3D? Chest { get; private set; }

    /// <summary>Les marches qui remontent au jour.</summary>
    public Node3D? WayOut { get; private set; }

    /// <summary>La trappe, s'il y a quelque chose en dessous.</summary>
    public Node3D? Hatch { get; private set; }

    /// <summary>L'objet posé à cet endroit du plan.</summary>
    public Node3D? PropAt(Vec2 at) => _placed.Find(p => Vec2.Distance(p.At, at) < 0.05f).Node;

    /// <summary>Le sol de la carte de combat.</summary>
    public Vector3 Arena => GlobalPosition + Pit;

    /// <summary>Lumière : le feu des vivants, ou les lampes froides de ceux qui n'en ont plus besoin.</summary>
    private Color _glow = new(1f, 0.66f, 0.36f);

    public override void _ExitTree() => Game.Instance.Settings.QualityChanged -= ApplyQuality;

    private void ApplyQuality() => GraphicsProfile.Apply(Air, Game.Instance.Settings.Quality, bounce: true, mist: true);

    public static DenView Create(DenPlan plan, Vector3 under, DenStyle style = DenStyle.Bandits, bool hatch = false)
    {
        var view = new DenView { Name = "Den", Plan = plan };
        view._glow = style switch
        {
            DenStyle.Garrison => new Color(0.45f, 0.72f, 1f),
            DenStyle.Nest => new Color(0.72f, 0.86f, 0.62f),
            DenStyle.Cistern => new Color(0.42f, 0.86f, 0.92f),
            _ => view._glow,
        };
        view.Dim = style == DenStyle.Quarry;
        if (view.Dim)
        {
            // Les occupants, eux, ne sont pas dessinés du tout hors de la lumière : la luminosité de l'écran n'y peut rien.
            view.Air.AmbientLightEnergy = 0.28f;
        }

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
            if (prop.Model.Length > 0 && view.Put(FolderOf(prop.Model) + prop.Model + ".glb", prop.At, prop.Yaw) is { } node)
            {
                node.Scale = Vector3.One * SizeOf(prop.Model);
                view._placed.Add((prop.At, node));
                if (prop.Model == DenPlan.Brazier && plan.RoomAt(prop.At) is { } dark)
                {
                    view._cold.Add((prop.At, dark));
                }

                if (prop.Model == "den_chest" && prop.At == plan.Chest)
                {
                    view.Chest = node;
                }
            }
        }

        if (hatch)
        {
            DenRoom last = plan.Rooms[^1];
            Vec2 away = plan.Hatch - last.Center;
            view.Hatch = view.Put(Modules + "den_hatch.glb", plan.Hatch, Mathf.Atan2(-away.X, -away.Y));
            // Une lueur d'en bas : on la devine depuis l'entrée de la salle.
            view.Light(plan.Hatch, 3.2f, 1.6f, 0.35f, Embers);
        }

        view.Roof(style);
        view.Light(Vec2.Zero, 7.5f, 2.2f);
        view.OpenWayOut();
        foreach (DenRoom room in plan.Rooms)
        {
            if (!view.Dim)
            {
                view.Light(room.Center, room.Radius + 3.5f, room.Lair ? 3.4f : 2.9f);
            }

            if (style == DenStyle.Cistern)
            {
                view.Fill(room);
            }
        }

        foreach (DenNook nook in plan.Nooks)
        {
            // De loin, la lueur dit s'il y a quelqu'un : chaude près des braises, faible ailleurs.
            bool embers = nook.Side.Kind == DenSideKind.Rest;
            if (view.Dim && !embers)
            {
                continue;
            }

            view.Light(embers ? nook.Spot : nook.Room.Center, nook.Room.Radius + 2.5f, embers ? 2.4f : nook.Side.Loop ? 2.6f : 1.5f, embers ? 0.8f : 2.4f, embers ? Embers : null);
        }

        foreach (DenNook nook in plan.Nooks.Where(n => n.Side.Loop))
        {
            if (style == DenStyle.Cistern)
            {
                view.Fill(nook.Room);
            }
        }

        // La fosse de combat a ses propres feux.
        foreach ((float x, float z) in new[] { (-5f, -4f), (5f, -3f), (0f, 6f) })
        {
            view.Light(new Vec2(Pit.X + x, Pit.Z + z), 13f, view.Dim ? 0.55f : 3.1f, 4.2f, view.Dim ? new Color(0.45f, 0.55f, 0.85f) : null);
        }

        return view;
    }

    /// <summary>Sous la voûte la plus basse : la caméra ne monte pas plus haut.</summary>
    private const float RoofHeight = 3.45f;

    /// <summary>La caméra tient-elle là, sans voir l'envers des murs ?</summary>
    public bool HoldsCamera(Vector3 world) => world.Y - GlobalPosition.Y < RoofHeight - 0.35f && Plan.Margin(On(world)) > -0.12f;

    /// <summary>
    /// Une voûte à facettes au-dessus de ce qui se parcourt : sans elle, on voyait du noir par-dessus les murs. Elle n'a qu'une
    /// face, tournée vers le sol.
    /// </summary>
    private void Roof(DenStyle style)
    {
        const float step = 1.7f;
        bool built = style is DenStyle.Garrison or DenStyle.Cistern;
        List<Vec2> spots = Plan.Pieces.Select(p => p.At).Concat(Plan.Rooms.Select(r => r.Center)).Concat(Plan.Nooks.Select(n => n.Room.Center)).ToList();
        int west = Mathf.FloorToInt((spots.Min(p => p.X) - 16f) / step), east = Mathf.CeilToInt((spots.Max(p => p.X) + 16f) / step);
        int north = Mathf.FloorToInt((spots.Min(p => p.Y) - 16f) / step), south = Mathf.CeilToInt((spots.Max(p => p.Y) + 16f) / step);
        Vector3 Corner(int x, int z) => new(x * step, RoofHeight + (built ? 0f : 0.32f * _noise.GetNoise2D(x * 31f, z * 47f)), z * step);
        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        Color stone = built ? new Color(0.27f, 0.29f, 0.34f) : new Color(0.25f, 0.23f, 0.25f);
        for (int x = west; x < east; x++)
        {
            for (int z = north; z < south; z++)
            {
                if (Plan.Margin(new Vec2((x + 0.5f) * step, (z + 0.5f) * step)) < -2.6f)
                {
                    continue;
                }

                Vector3 a = Corner(x, z), b = Corner(x + 1, z), c = Corner(x + 1, z + 1), d = Corner(x, z + 1);
                foreach (Vector3[] face in (x + z) % 2 == 0 ? new[] { new[] { a, c, b }, new[] { a, d, c } } : new[] { new[] { a, d, b }, new[] { b, d, c } })
                {
                    Vector3 normal = (face[2] - face[0]).Cross(face[1] - face[0]).Normalized();
                    bool down = normal.Y < 0f;
                    tool.SetColor(stone * (0.92f + (0.16f * Mathf.PosMod((x * 0.37f) + (z * 0.61f), 1f))));
                    foreach (Vector3 point in down ? face : new[] { face[0], face[2], face[1] })
                    {
                        tool.SetNormal(down ? normal : -normal);
                        tool.AddVertex(point);
                    }
                }
            }
        }

        AddChild(new MeshInstance3D
        {
            Name = "Roof",
            Mesh = tool.Commit(),
            MaterialOverride = new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 0.95f },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
    }

    private static string FolderOf(string model)
        => model.StartsWith("den_", System.StringComparison.Ordinal) || model.StartsWith("vault_", System.StringComparison.Ordinal) ? Modules
            : model.StartsWith("hall_", System.StringComparison.Ordinal) ? Furniture
            : model == "ore_pile" ? Village : Goods;

    /// <summary>Caisses et sacs sont modelés à la taille des dalles du monde : ici, on marche à côté.</summary>
    private static float SizeOf(string model) => model switch { "crate" => 5f, "sack" => 6.5f, _ => 1f };

    /// <summary>
    /// Les marches qui remontent, et le jour derrière la porte : froid quand tout le reste est chaud, on le voit de loin.
    /// </summary>
    private void OpenWayOut()
    {
        WayOut = Put(Modules + Plan.WayOutModel + ".glb", Vec2.Zero, 0f);
        // Le jour n'a qu'une face, tournée vers la salle : la caméra passe derrière sans être éblouie.
        AddChild(new MeshInstance3D
        {
            Name = "Daylight",
            Mesh = new QuadMesh { Size = new Vector2(1.6f, 2.1f) },
            MaterialOverride = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                AlbedoColor = Day * 1.05f,
                DisableFog = true,
            },
            Position = new Vector3(Plan.WayOut.X, 3.18f, Plan.WayOut.Y + 0.02f),
            Rotation = new Vector3(0f, Mathf.Pi, 0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
        // Un faisceau descend les marches et s'étale dans l'entrée.
        var beam = new SpotLight3D
        {
            Position = new Vector3(Plan.WayOut.X, 4.1f, Plan.WayOut.Y - 0.15f),
            LightColor = Day,
            LightEnergy = 7f,
            SpotRange = 11f,
            SpotAngle = 38f,
            SpotAttenuation = 0.8f,
            LightVolumetricFogEnergy = 5f,
            ShadowEnabled = true,
        };
        AddChild(beam);
        beam.LookAtFromPosition(beam.Position, new Vector3(0f, 0f, 1.6f));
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

    /// <summary>De l'eau aux chevilles, d'un mur à l'autre.</summary>
    private void Fill(DenRoom room)
    {
        var water = new ShaderMaterial { Shader = GD.Load<Shader>("res://Assets/Shaders/world_water.gdshader") };
        // Cette eau est partagée avec le monde, qui la voile de brume : ici, tout est vu.
        Image clear = Image.CreateEmpty(1, 1, false, Image.Format.R8);
        clear.Fill(Colors.White);
        water.SetShaderParameter("fog_map", ImageTexture.CreateFromImage(clear));
        water.SetShaderParameter("sky_color", new Color(0.03f, 0.08f, 0.10f));
        water.SetShaderParameter("shallow", new Color(0.05f, 0.20f, 0.22f));
        water.SetShaderParameter("reflect_steps", 14);
        AddChild(new MeshInstance3D
        {
            Name = "Water",
            Mesh = new CylinderMesh { TopRadius = room.Radius + 0.1f, BottomRadius = room.Radius + 0.1f, Height = 0.02f, RadialSegments = 24, Rings = 1, CapBottom = false, Material = water },
            Position = new Vector3(room.Center.X, 0.15f, room.Center.Y),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
    }

    /// <summary>Allume les braseros que ces porteurs de lanterne longent.</summary>
    /// <returns>Où un feu vient de prendre.</returns>
    public IReadOnlyList<Vector3> Kindle(IReadOnlyList<Vec2> bearers)
    {
        var caught = new List<Vector3>();
        for (int i = _cold.Count - 1; i >= 0; i--)
        {
            (Vec2 at, DenRoom room) = _cold[i];
            if (!bearers.Any(b => Vec2.Distance(b, at) < KindleReach))
            {
                continue;
            }

            _cold.RemoveAt(i);
            _lit.Add(room);
            Node3D fire = CombatGroundView.BrazierFire();
            fire.Position = new Vector3(at.X, 0f, at.Y);
            AddChild(fire);
            Light(room.Center, room.Radius + 3.5f, room.Lair ? 2.9f : 2.4f);
            caught.Add(At(at));
        }

        return caught;
    }

    /// <summary>Voit-on qui se tient là ?</summary>
    public bool Shows(Vec2 at, IReadOnlyList<Vec2> bearers)
        => !Dim || _lit.Any(r => Vec2.Distance(r.Center, at) <= r.Radius + 0.5f) || bearers.Any(b => Vec2.Distance(b, at) <= LanternSight);

    /// <summary>Un objet laissé là, avec une lueur : on le voit depuis l'entrée de la salle.</summary>
    public Node3D? Drop(string model, Vec2 at)
    {
        if (Put(FolderOf(model) + model + ".glb", at, 0.6f) is not { } node)
        {
            return null;
        }

        node.Scale = Vector3.One * SizeOf(model);
        Light(at, 2.6f, 1.4f, 0.7f, Embers);
        return node;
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
