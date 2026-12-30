using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;

namespace Isekai.Presentation.World;

/// <summary>Ce qu'on voit quand un coup porte (selon l'arme et selon ce qu'elle touche), et la vie du visage et des étoffes.</summary>
public partial class UnitView
{
    private static readonly Color FireGlow = new(1f, 0.45f, 0.12f), FrostGlow = new(0.45f, 0.78f, 1f), ArcaneGlow = new(0.55f, 0.45f, 1f), VenomGlow = new(0.45f, 0.9f, 0.25f);

    /// <summary>L'arme du prochain geste : son sillage est fin pour une dague, large pour une hache, coloré pour un sort.</summary>
    public void Wield(StrikeSound strike)
    {
        if (_held.Count == 0 && _trail is null)
        {
            return;
        }

        if (_trail is null)
        {
            AddChild(_trail = new WeaponTrail { Name = "WeaponTrail" });
        }

        (float width, float strength, Color? tint) = strike switch
        {
            StrikeSound.Dagger => (0.55f, 0.35f, null),
            StrikeSound.Axe => (1.5f, 0.4f, new Color(1f, 0.86f, 0.66f)),
            StrikeSound.Staff => (0.9f, 0.3f, new Color(0.62f, 0.74f, 1f)),
            StrikeSound.Fire => (1.2f, 0.7f, FireGlow),
            StrikeSound.Frost => (1.1f, 0.6f, FrostGlow),
            StrikeSound.Arcane => (1.1f, 0.6f, ArcaneGlow),
            StrikeSound.Venom => (0.8f, 0.5f, VenomGlow),
            _ => (1f, 0.3f, (Color?)null),
        };
        _trail.Width = width;
        // Une belle lame garde son avantage : l'arme donne un minimum, jamais un maximum.
        _trail.Strength = Mathf.Max(_visual.Trail, strength);
        _trail.Tint = tint is { } element && (_visual.Trail <= 0f || strike >= StrikeSound.Fire) ? element : _visual.TrailColor;
    }

    /// <summary>Ce qui vole quand on est touché : de quoi l'on est fait, et ce que l'arme laisse derrière elle.</summary>
    public void Shatter(Vector3 from, StrikeSound strike, float severity, bool lit)
    {
        Vector3 away = (GlobalPosition - from) with { Y = 0f };
        away = away.LengthSquared() > 0.0001f ? away.Normalized() : Vector3.Back;
        int amount = 5 + (int)(12 * severity);
        switch (_visual.Body)
        {
            case BodySound.Stone:
                Spray(away, ChipMesh, new Color(0.42f, 0.40f, 0.38f), amount, 3f, 14f, 0.8f, 1.7f);
                break;
            case BodySound.Bone:
                Spray(away, ChipMesh, new Color(0.85f, 0.80f, 0.66f), amount, 4f, 13f, 0.7f, 0.9f);
                break;
            case BodySound.Slime:
                Spray(away, DropMesh, _visual.ImpactColor, amount, 3.4f, 15f, 0.7f, 1.4f);
                break;
            case BodySound.Ghost:
                // Un esprit ne saigne pas : il s'effiloche vers le haut.
                Spray(Vector3.Up, DropMesh, new Color(0.62f, 0.82f, 1f), amount, 1.1f, -1.4f, 1.1f, 0.9f);
                break;
        }

        Color? glow = strike switch { StrikeSound.Fire => FireGlow, StrikeSound.Frost => FrostGlow, StrikeSound.Arcane => ArcaneGlow, StrikeSound.Venom => VenomGlow, _ => null };
        if (glow is { } element)
        {
            Spray(away + Vector3.Up, SparkMesh, element, amount + 6, 3f, strike == StrikeSound.Fire ? -2f : 5f, 0.7f, 1.7f, bright: true);
        }

        if (lit && (glow is not null || severity > 0.85f))
        {
            Glow(glow ?? new Color(1f, 0.85f, 0.6f), 2f + (3f * severity));
        }
    }

    /// <summary>La garde a tenu : le métal étincelle.</summary>
    public void Clang(Vector3 from, bool lit)
    {
        Vector3 toward = (from - GlobalPosition) with { Y = 0f };
        toward = toward.LengthSquared() > 0.0001f ? toward.Normalized() : Vector3.Back;
        Spray(toward + (Vector3.Up * 0.4f), SparkMesh, new Color(1f, 0.82f, 0.45f), 16, 7f, 16f, 0.35f, 0.9f, bright: true);
        if (lit)
        {
            Glow(new Color(1f, 0.82f, 0.5f), 1.6f);
        }
    }

    /// <summary>Une lueur brève sur tout ce qui est autour : c'est elle qui fait croire au feu et à la foudre.</summary>
    private void Glow(Color color, float energy)
    {
        var light = new OmniLight3D { LightColor = color, LightEnergy = energy, OmniRange = 6f, OmniAttenuation = 1.2f, Position = new Vector3(0f, _visual.LabelHeight * 0.6f, 0f) };
        AddChild(light);
        Tween tween = light.CreateTween();
        tween.TweenProperty(light, "light_energy", 0f, 0.35).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        tween.TweenCallback(Callable.From(light.QueueFree));
    }

    private void Spray(Vector3 direction, Mesh mesh, Color color, int amount, float speed, float fall, double life, float size, bool bright = false)
    {
        var bits = new CpuParticles3D
        {
            Emitting = false,
            OneShot = true,
            Amount = amount,
            Lifetime = life,
            Explosiveness = 1f,
            Direction = (direction + (Vector3.Up * 0.7f)).Normalized(),
            Spread = 48f,
            InitialVelocityMin = speed * 0.45f,
            InitialVelocityMax = speed,
            AngularVelocityMin = -500f,
            AngularVelocityMax = 500f,
            Gravity = Vector3.Down * fall,
            ScaleAmountMin = size * 0.5f,
            ScaleAmountMax = size,
            ScaleAmountCurve = ShrinkCurve,
            Mesh = mesh,
            // La matière lit une couleur linéaire : sans conversion, le feu et le givre sortaient presque blancs.
            Color = bright ? color.SrgbToLinear() * 1.7f : color.SrgbToLinear(),
            Position = new Vector3(0f, _visual.LabelHeight * 0.5f, 0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(bits);
        bits.Emitting = true;
        bits.Finished += bits.QueueFree;
    }

    private static Material Bit(bool lit) => new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 0.9f, ShadingMode = lit ? BaseMaterial3D.ShadingModeEnum.PerPixel : BaseMaterial3D.ShadingModeEnum.Unshaded };

    private static readonly Mesh ChipMesh = new PrismMesh { Size = new Vector3(0.13f, 0.10f, 0.09f), Material = Bit(true) };
    private static readonly Mesh DropMesh = new SphereMesh { Radius = 0.06f, Height = 0.12f, RadialSegments = 6, Rings = 3, Material = Bit(true) };
    private static readonly Mesh SparkMesh = new BoxMesh { Size = new Vector3(0.03f, 0.03f, 0.03f), Material = Bit(false) };

    // ───────────────────────────── Paupières et étoffes ─────────────────────────────

    /// <summary>Au-delà, un clignement ne se voit plus.</summary>
    private const float BlinkWithin = 12f;

    private List<(MeshInstance3D Mesh, int Surface, Material? Open, Material Lid)>? _eyes;
    private float _untilBlink;
    private bool _shut;

    /// <summary>
    /// Les yeux sont des surfaces à part du modèle : les fermer un instant, c'est leur donner la matière de la peau.
    /// Rien n'est ajouté au modèle, et seuls ceux qu'on voit de près clignent.
    /// </summary>
    private void Blink(float dt)
    {
        _untilBlink -= dt;
        if (_untilBlink > 0f)
        {
            return;
        }

        if (_shut)
        {
            _eyes!.ForEach(e => SetEye(e, e.Open));
            _shut = false;
            _untilBlink = 2f + (GD.Randf() * 4f);
            return;
        }

        _untilBlink = 2f + (GD.Randf() * 4f);
        if (_isDead || _model is null || !IsVisibleInTree() || GetViewport().GetCamera3D() is not { } eye || eye.GlobalPosition.DistanceTo(GlobalPosition) > BlinkWithin)
        {
            return;
        }

        // Relevés à chaque fois : la tenue, le visage ou la couleur des yeux ont pu changer.
        _eyes = Eyes(_model);
        if (_eyes.Count > 0)
        {
            _eyes.ForEach(e => SetEye(e, e.Lid));
            _shut = true;
            _untilBlink = 0.11f;
        }
    }

    /// <summary>Ferme les yeux tout de suite (scène d'essai).</summary>
    public void CloseEyes() => _untilBlink = _shut ? 0.2f : 0f;

    private static void SetEye((MeshInstance3D Mesh, int Surface, Material? Open, Material Lid) eye, Material? material)
    {
        if (IsInstanceValid(eye.Mesh))
        {
            eye.Mesh.SetSurfaceOverrideMaterial(eye.Surface, material);
        }
    }

    private static List<(MeshInstance3D, int, Material?, Material)> Eyes(Node3D model)
    {
        var eyes = new List<(MeshInstance3D, int, Material?, Material)>();
        List<(MeshInstance3D Mesh, int Surface, string Name)> all = model.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>().Where(m => m.Visible && m.Mesh is not null)
            .SelectMany(m => Enumerable.Range(0, m.Mesh.GetSurfaceCount()).Select(i => (m, i, m.Mesh.SurfaceGetMaterial(i)?.ResourceName ?? string.Empty))).ToList();
        (MeshInstance3D Mesh, int Surface, string Name) skin = all.FirstOrDefault(s => s.Name.StartsWith("peau", System.StringComparison.Ordinal));
        if (skin.Mesh is not null)
        {
            Material lid = skin.Mesh.GetActiveMaterial(skin.Surface);
            eyes.AddRange(all.Where(s => s.Name == "oeil" || s.Name.StartsWith("iris", System.StringComparison.Ordinal)).Select(s => (s.Mesh, s.Surface, (Material?)s.Mesh.GetSurfaceOverrideMaterial(s.Surface), lid)));
        }

        return eyes;
    }

    private static readonly Dictionary<(Color, float), ShaderMaterial> Cloths = new();
    private readonly List<MeshInstance3D> _cloak = new();
    private Vector3 _cloakAt;
    private float _drag;

    /// <summary>Donne à la cape une étoffe qui flotte. À rappeler quand la tenue change.</summary>
    private void Drape()
    {
        _cloak.Clear();
        if (_visual.Cloak.Length == 0 || _model is null)
        {
            return;
        }

        foreach (MeshInstance3D mesh in _model.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>().Where(m => m.Visible && m.Mesh is not null && m.GetParent() is Skeleton3D))
        {
            for (int i = 0; i < mesh.Mesh.GetSurfaceCount(); i++)
            {
                if (mesh.Mesh.SurfaceGetMaterial(i) is not BaseMaterial3D plain || !_visual.Cloak.Contains(plain.ResourceName))
                {
                    continue;
                }

                BaseMaterial3D worn = mesh.GetSurfaceOverrideMaterial(i) as BaseMaterial3D ?? plain;
                if (!Cloths.TryGetValue((worn.AlbedoColor, worn.Roughness), out ShaderMaterial? cloth))
                {
                    cloth = new ShaderMaterial { Shader = GD.Load<Shader>("res://Assets/Shaders/cloak.gdshader") };
                    Color tone = worn.AlbedoColor.SrgbToLinear();
                    cloth.SetShaderParameter("tone", new Vector3(tone.R, tone.G, tone.B));
                    cloth.SetShaderParameter("rough", worn.Roughness);
                    Cloths[(worn.AlbedoColor, worn.Roughness)] = cloth;
                }

                mesh.SetSurfaceOverrideMaterial(i, cloth);
                if (!_cloak.Contains(mesh))
                {
                    _cloak.Add(mesh);
                }
            }
        }
    }

    /// <summary>La cape suit l'allure, avec un temps de retard.</summary>
    private void Billow(float dt)
    {
        if (_cloak.Count == 0)
        {
            return;
        }

        float speed = GlobalPosition.DistanceTo(_cloakAt) / dt;
        _cloakAt = GlobalPosition;
        // Un grand saut est un changement de lieu, pas une course.
        float wanted = speed > 20f ? 0f : Mathf.Clamp(speed / 6f, 0f, 1f);
        float drag = Mathf.MoveToward(_drag, wanted, dt * 2.5f);
        if (!Mathf.IsEqualApprox(drag, _drag))
        {
            _drag = drag;
            _cloak.ForEach(m => m.SetInstanceShaderParameter("drag", drag));
        }
    }
}
