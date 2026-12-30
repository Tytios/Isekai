using Godot;
using Isekai.Data;

namespace Isekai.Presentation.World;

/// <summary>Point de lumière nocturne : lampadaire, torche ou feu follet.</summary>
public enum LampKind
{
    Post,
    Torch,
    Wisp,

    /// <summary>La vasque d'une Spire : le modèle est déjà là, il ne manque que le feu.</summary>
    Bowl,
}

/// <summary>
/// Lampe du monde : elle s'allume toute seule à la tombée de la nuit (voir <see cref="Atmosphere"/>)
/// et vacille. Les feux follets, bleus, flottent en plus au-dessus du sol.
/// </summary>
public partial class LampView : Node3D
{
    private const string Models = "res://Assets/Models/Generated/village/";
    private static readonly Color WispColor = new(0.30f, 0.62f, 1f);

    private OmniLight3D _light = null!;
    private MeshInstance3D? _halo;
    private CpuParticles3D? _flames;
    private LampKind _kind;
    private float _energy = 3f;
    private float _lit;
    private double _time;
    private Vector3 _restPosition;

    public static LampView Create(LampKind kind, int seed = 0)
    {
        var lamp = new LampView { Name = kind.ToString(), _kind = kind, _time = seed * 1.7 };
        lamp.Build();
        return lamp;
    }

    /// <summary>Réglages communs des lampes (couleur, force, portée).</summary>
    public void Setup(AtmosphereResource data)
    {
        _energy = _kind == LampKind.Wisp ? data.LampEnergy * 0.45f : data.LampEnergy;
        _light.LightColor = _kind == LampKind.Wisp ? WispColor : data.LampColor;
        _light.OmniRange = _kind switch { LampKind.Wisp => data.LampRange * 0.55f, LampKind.Torch => data.LampRange * 0.85f, _ => data.LampRange };
    }

    public void SetLit(float lit) => _lit = lit;

    /// <summary>Faux tant que l'endroit n'a pas été exploré : la lampe reste cachée.</summary>
    public bool Known { get; set; } = true;

    public override void _Process(double delta)
    {
        Visible = Known && (_kind != LampKind.Wisp || _lit > 0.3f);
        if (!Visible)
        {
            return;
        }

        _time += delta;
        float t = (float)_time;
        // Une lanterne tremble à peine ; une torche vit.
        float depth = _kind is LampKind.Torch or LampKind.Bowl ? 0.16f : 0.05f;
        float flicker = 1f + depth * (0.6f * Mathf.Sin(t * 9.3f) + 0.4f * Mathf.Sin(t * 21.7f + 1.3f));
        _light.LightEnergy = _energy * _lit * flicker;
        _light.Visible = _lit > 0.02f;
        if (_flames is not null)
        {
            _flames.Emitting = _lit > 0.15f;
        }

        if (_kind == LampKind.Wisp)
        {
            // Dérive lente en huit au-dessus du sol.
            _light.Position = _restPosition + new Vector3(Mathf.Sin(t * 0.43f) * 1.8f, 0.35f * Mathf.Sin(t * 1.1f), Mathf.Sin(t * 0.86f) * 0.9f);
            _halo!.Position = _light.Position;
            _halo.Scale = Vector3.One * (0.85f + 0.2f * Mathf.Sin(t * 3.1f));
        }
    }

    private void Build()
    {
        _restPosition = _kind switch { LampKind.Post => new Vector3(0.47f, 2.25f, 0f), LampKind.Torch => new Vector3(0f, 1.8f, 0f), LampKind.Bowl => new Vector3(0f, 1.6f, 0f), _ => new Vector3(0f, 1.3f, 0f) };
        if (_kind is LampKind.Post or LampKind.Torch && GD.Load<PackedScene>(Models + (_kind == LampKind.Post ? "lamp_post.glb" : "torch.glb"))?.Instantiate<Node3D>() is { } model)
        {
            AddChild(model);
        }

        _light = new OmniLight3D
        {
            Position = _restPosition,
            OmniAttenuation = 1.3f,
            ShadowEnabled = false,
            LightVolumetricFogEnergy = 1.4f,
            DistanceFadeEnabled = true,
            DistanceFadeBegin = 55f,
            DistanceFadeLength = 15f,
        };
        AddChild(_light);

        if (_kind == LampKind.Wisp)
        {
            _halo = new MeshInstance3D { Mesh = new QuadMesh { Size = new Vector2(0.55f, 0.55f), Material = Atmosphere.GlowMaterial(WispColor, 3f) }, Position = _restPosition, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            ((BaseMaterial3D)_halo.Mesh.SurfaceGetMaterial(0)).BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled;
            AddChild(_halo);
        }
        else if (_kind is LampKind.Torch or LampKind.Bowl)
        {
            bool bowl = _kind == LampKind.Bowl;
            AddChild(_flames = bowl ? Flames(0.30f, 1.5f) : Flames(0.16f, 1f));
            _flames.Position = new Vector3(0f, bowl ? 1.15f : 1.55f, 0f);
        }
    }

    /// <summary>Flammes à facettes : éclats qui montent en rétrécissant, du jaune au rouge.</summary>
    public static CpuParticles3D Flames(float radius, float size)
    {
        var shrink = new Curve();
        shrink.AddPoint(new Vector2(0f, 0.55f));
        shrink.AddPoint(new Vector2(0.25f, 1f));
        shrink.AddPoint(new Vector2(1f, 0f));
        return new CpuParticles3D
        {
            Amount = 16,
            Lifetime = 0.7,
            Preprocess = 1,
            EmissionShape = CpuParticles3D.EmissionShapeEnum.Sphere,
            EmissionSphereRadius = radius,
            Direction = Vector3.Up,
            Spread = 12f,
            Gravity = new Vector3(0f, 1.6f, 0f),
            InitialVelocityMin = 0.5f * size,
            InitialVelocityMax = 1.1f * size,
            AngleMin = 0f,
            AngleMax = 360f,
            ScaleAmountMin = 0.7f * size,
            ScaleAmountMax = 1.3f * size,
            ScaleAmountCurve = shrink,
            ColorRamp = new Gradient { Colors = new[] { new Color(3.4f, 2.0f, 0.6f), new Color(2.6f, 0.75f, 0.12f), new Color(0.7f, 0.10f, 0.03f) }, Offsets = new[] { 0f, 0.45f, 1f } },
            Mesh = new PrismMesh { Size = new Vector3(0.13f, 0.20f, 0.13f), Material = UnitView.Kept("flame", new() { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, VertexColorUseAsAlbedo = true }) },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
    }
}
