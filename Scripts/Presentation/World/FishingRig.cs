using Godot;
using Isekai.Simulation.Common;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>Un bon coin : des ronds dans l'eau, et de temps en temps un poisson qui saute.</summary>
public partial class FishingSpot : Node3D
{
    private const string FishModel = "res://Assets/Models/Generated/gather/river_fish.glb";
    private double _next = 1.5;

    /// <summary>Combien de prises y restent avant qu'il ne se vide.</summary>
    public int Left { get; set; } = Fishing.CatchesPerSpot;

    /// <summary>Quelqu'un y pêche : plus personne ne saute.</summary>
    public bool Calm { get; set; }

    /// <summary>Une espèce rare vit ici : de temps en temps, un rond doré.</summary>
    public bool IsRare { get; set; }

    /// <summary>Appelé quand un poisson retombe (le bruit).</summary>
    public System.Action<Vector3>? Splashed { get; set; }

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree())
        {
            return;
        }

        _next -= delta;
        if (_next > 0)
        {
            return;
        }

        _next = 1.6 + (GD.Randf() * 2.4);
        Ring(this, new Vector3((float)GD.RandRange(-1.1, 1.1), 0f, (float)GD.RandRange(-1.1, 1.1)), 0.5f, 1.7f, IsRare && GD.Randf() < 0.35f);
        if (!Calm && GD.Randf() < 0.22f)
        {
            Leap();
        }
    }

    /// <summary>Un rond qui s'élargit et s'efface.</summary>
    public static void Ring(Node3D parent, Vector3 at, float radius, float seconds, bool golden = false)
    {
        var material = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, AlbedoColor = golden ? new Color(1f, 0.82f, 0.4f, 0.6f) : new Color(0.75f, 0.9f, 1f, 0.42f) };
        var ring = new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 0.93f, OuterRadius = 1f, Rings = 18, RingSegments = 3, Material = material },
            Position = at + (Vector3.Up * 0.06f),
            Scale = new Vector3(0.1f, 0.05f, 0.1f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        parent.AddChild(ring);
        Tween tween = ring.CreateTween().SetParallel();
        tween.TweenProperty(ring, "scale", new Vector3(radius, 0.05f, radius), seconds).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(material, "albedo_color:a", 0f, seconds);
        tween.Chain().TweenCallback(Callable.From(ring.QueueFree));
    }

    /// <summary>Un poisson d'un mètre dans son fichier, mis à la taille voulue.</summary>
    public static Node3D NewFish(float length)
    {
        var fish = GD.Load<PackedScene>(FishModel).Instantiate<Node3D>();
        fish.Scale = Vector3.One * length;
        return fish;
    }

    private void Leap()
    {
        Node3D fish = NewFish(0.42f);
        AddChild(fish);
        float yaw = GD.Randf() * Mathf.Tau;
        var way = new Vector3(Mathf.Cos(yaw), 0f, Mathf.Sin(yaw));
        Tween tween = fish.CreateTween();
        tween.TweenMethod(Callable.From<float>(t =>
        {
            // Une parabole, le nez dans le sens du saut.
            fish.Position = (way * (t - 0.5f) * 1.5f) + (Vector3.Up * ((2.6f * t * (1f - t)) - 0.12f));
            fish.Rotation = new Vector3(0f, Mathf.Pi - yaw, Mathf.Lerp(-0.9f, 0.9f, t));
        }), 0f, 1f, 0.75);
        tween.TweenCallback(Callable.From(() =>
        {
            Ring(this, fish.Position with { Y = 0f }, 0.9f, 1.1f);
            Splashed?.Invoke(fish.GlobalPosition);
            fish.QueueFree();
        }));
    }
}

/// <summary>
/// La canne, le fil et le bouchon. La canne suit la main du pêcheur mais garde sa propre inclinaison : elle plie quand
/// ça tire, et le fil pend ou se tend.
/// </summary>
public partial class FishingRig : Node3D
{
    private const float RodLength = 2.7f;
    private const int RodJoints = 7;
    private const int LineJoints = 14;

    private readonly ImmediateMesh _drawn = new();
    private readonly StandardMaterial3D _wood = new() { AlbedoColor = new Color(0.30f, 0.19f, 0.11f), Roughness = 0.9f, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
    private readonly StandardMaterial3D _thread = new() { AlbedoColor = new Color(0.85f, 0.88f, 0.92f, 0.75f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha };
    private readonly Node3D _float = new() { Name = "Float" };
    private float _lift = 0.62f;
    private float _bend;

    public UnitView Bearer { get; set; } = null!;

    /// <summary>Où se pose le bouchon (repère du monde, à la surface).</summary>
    public Vector3 Water { get; set; }

    /// <summary>Inclinaison voulue de la canne, en radians au-dessus de l'horizon.</summary>
    public float Lift { get; set; } = 0.62f;

    /// <summary>De combien elle plie, de 0 à 1.</summary>
    public float Bend { get; set; }

    /// <summary>De combien le bouchon s'enfonce, en mètres.</summary>
    public float Dip { get; set; }

    public bool FloatShown
    {
        get => _float.Visible;
        set => _float.Visible = value;
    }

    /// <summary>Couleur du bois.</summary>
    public Color Wood
    {
        get => _wood.AlbedoColor;
        set => _wood.AlbedoColor = value;
    }

    public Vector3 FloatAt => _float.GlobalPosition;

    public override void _Ready()
    {
        TopLevel = true;
        AddChild(new MeshInstance3D { Mesh = _drawn });
        // Un petit cône blanc et rouge, à pans.
        foreach ((float y, float top, float bottom, float height, Color color) in new[] { (0.02f, 0.055f, 0.02f, 0.09f, new Color(0.9f, 0.88f, 0.82f)), (0.10f, 0.012f, 0.055f, 0.08f, new Color(0.75f, 0.13f, 0.10f)) })
        {
            _float.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = top, BottomRadius = bottom, Height = height, RadialSegments = 7, Rings = 1, Material = new StandardMaterial3D { AlbedoColor = color, Roughness = 0.6f } }, Position = Vector3.Up * y });
        }

        AddChild(_float);
        _float.GlobalPosition = Water;
    }

    /// <summary>Le bout de la canne, où pend le fil.</summary>
    public Vector3 Tip { get; private set; }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _lift = Mathf.Lerp(_lift, Lift, 1f - Mathf.Exp(-9f * dt));
        _bend = Mathf.Lerp(_bend, Bend, 1f - Mathf.Exp(-8f * dt));
        Vector3 hand = Bearer.HandAt;
        Vector3 flat = Water - hand;
        flat.Y = 0f;
        flat = flat.LengthSquared() < 0.01f ? Bearer.Forward : flat.Normalized();

        var rod = new Vector3[RodJoints + 1];
        rod[0] = hand - (((flat * Mathf.Cos(_lift)) + (Vector3.Up * Mathf.Sin(_lift))) * 0.35f);
        for (int i = 1; i <= RodJoints; i++)
        {
            // La pointe plie plus que le talon.
            float share = i / (float)RodJoints, angle = _lift - (_bend * 1.25f * share * share);
            rod[i] = rod[i - 1] + (((flat * Mathf.Cos(angle)) + (Vector3.Up * Mathf.Sin(angle))) * (RodLength / RodJoints));
        }

        Tip = rod[^1];
        if (FloatShown)
        {
            float swell = Mathf.Sin(Time.GetTicksMsec() * 0.0022f) * 0.025f;
            _float.GlobalPosition = _float.GlobalPosition.Lerp(Water + (Vector3.Up * (swell - Dip)), 1f - Mathf.Exp(-14f * dt));
            _float.Rotation = new Vector3(Mathf.Sin(Time.GetTicksMsec() * 0.0017f) * 0.12f, 0f, Mathf.Clamp(Dip * 2f, 0f, 0.7f));
        }

        _drawn.ClearSurfaces();
        _drawn.SurfaceBegin(Mesh.PrimitiveType.Triangles, _wood);
        for (int i = 0; i < RodJoints; i++)
        {
            Tube(rod[i], rod[i + 1], Mathf.Lerp(0.024f, 0.007f, i / (float)RodJoints), Mathf.Lerp(0.024f, 0.007f, (i + 1f) / RodJoints), 5);
        }

        _drawn.SurfaceEnd();
        if (!FloatShown)
        {
            return;
        }

        _drawn.SurfaceBegin(Mesh.PrimitiveType.Triangles, _thread);
        Vector3 to = _float.GlobalPosition + (Vector3.Up * 0.12f), last = Tip;
        float sag = Mathf.Lerp(0.55f, 0f, Mathf.Clamp(_bend * 2.2f, 0f, 1f));
        for (int i = 1; i <= LineJoints; i++)
        {
            float t = i / (float)LineJoints;
            Vector3 next = Tip.Lerp(to, t) + (Vector3.Down * (sag * 4f * t * (1f - t)));
            next.Y = Mathf.Max(next.Y, Water.Y + 0.02f);
            Tube(last, next, 0.006f, 0.006f, 3);
            last = next;
        }

        _drawn.SurfaceEnd();
    }

    private void Tube(Vector3 from, Vector3 to, float r0, float r1, int sides)
    {
        Vector3 along = (to - from).Normalized();
        Vector3 x = along.Cross(Mathf.Abs(along.Y) > 0.95f ? Vector3.Right : Vector3.Up).Normalized(), y = along.Cross(x);
        for (int k = 0; k < sides; k++)
        {
            float a = Mathf.Tau * k / sides, b = Mathf.Tau * (k + 1) / sides;
            Vector3 u = (x * Mathf.Cos(a)) + (y * Mathf.Sin(a)), v = (x * Mathf.Cos(b)) + (y * Mathf.Sin(b));
            _drawn.SurfaceSetNormal((u + v).Normalized());
            foreach (Vector3 corner in new[] { from + (u * r0), to + (u * r1), to + (v * r1), from + (u * r0), to + (v * r1), from + (v * r0) })
            {
                _drawn.SurfaceAddVertex(corner);
            }
        }
    }
}
