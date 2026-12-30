using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Isekai.Presentation.World;

/// <summary>Sillage laissé par la lame pendant un coup : rien pour une lame émoussée, un ruban de lumière pour une bonne lame.</summary>
public partial class WeaponTrail : MeshInstance3D
{
    /// <summary>En dessous, la lame ne fend pas l'air (elle s'arme, ou se range), en m/s.</summary>
    private const float MinSpeed = 3.5f;
    private const float ShortLife = 0.10f;
    private const float LongLife = 0.24f;

    private readonly List<(Vector3 Tip, Vector3 Root, float Age)> _path = new();
    private readonly ImmediateMesh _ribbon = new();
    private Node3D? _blade;
    private Vector3 _tip;
    private float _left;
    private Vector3 _last;

    /// <summary>De 0 (rien) à 1 (le plus large et le plus long).</summary>
    public float Strength { get; set; }

    public Color Tint { get; set; } = Colors.White;

    /// <summary>Largeur du ruban : fin pour une dague, large pour une hache.</summary>
    public float Width { get; set; } = 1f;

    /// <summary>Le dernier coup a bien laissé un sillage (contrôles).</summary>
    public int Drawn { get; private set; }

    public override void _Ready()
    {
        TopLevel = true;
        Mesh = _ribbon;
        CastShadow = ShadowCastingSetting.Off;
        MaterialOverride = UnitView.Kept("sillage", new()
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            VertexColorUseAsAlbedo = true,
        });
        SetProcess(false);
    }

    /// <summary>Suit l'arme le temps d'un geste.</summary>
    public void Follow(Node3D blade, float seconds)
    {
        if (Strength <= 0f)
        {
            return;
        }

        _tip = FarEnd(blade);
        if (_tip.Length() < 0.2f)
        {
            return;
        }

        _blade = blade;
        _left = seconds;
        _path.Clear();
        _last = blade.GlobalTransform * _tip;
        SetProcess(true);
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        float life = Mathf.Lerp(ShortLife, LongLife, Strength);
        for (int i = _path.Count - 1; i >= 0; i--)
        {
            (Vector3 tip, Vector3 root, float age) = _path[i];
            _path[i] = (tip, root, age + dt);
        }

        _path.RemoveAll(p => p.Age > life);
        _left -= dt;
        if (_left > 0f && _blade is not null && IsInstanceValid(_blade) && _blade.IsInsideTree() && dt > 0f)
        {
            Transform3D at = _blade.GlobalTransform;
            Vector3 tip = at * _tip;
            if (tip.DistanceTo(_last) / dt > MinSpeed)
            {
                _path.Add((tip, at * (_tip * Mathf.Clamp(1f - ((1f - Mathf.Lerp(0.72f, 0.30f, Strength)) * Width), 0.05f, 0.95f)), 0f));
            }

            _last = tip;
        }

        _ribbon.ClearSurfaces();
        if (_path.Count > 1)
        {
            Drawn++;
            _ribbon.SurfaceBegin(Mesh.PrimitiveType.TriangleStrip);
            foreach ((Vector3 tip, Vector3 root, float age) in _path)
            {
                float glow = (1f - (age / life)) * Mathf.Lerp(0.22f, 0.75f, Strength);
                _ribbon.SurfaceSetColor(new Color(Tint, glow));
                _ribbon.SurfaceAddVertex(tip);
                _ribbon.SurfaceSetColor(new Color(Tint, 0f));
                _ribbon.SurfaceAddVertex(root);
            }

            _ribbon.SurfaceEnd();
        }
        else if (_left <= 0f && _path.Count == 0)
        {
            _blade = null;
            SetProcess(false);
        }
    }

    /// <summary>La pointe : le bout du modèle le plus loin de la main, le long de l'arme.</summary>
    private static Vector3 FarEnd(Node3D blade)
    {
        Vector3 far = Vector3.Zero;
        foreach (MeshInstance3D mesh in blade.FindChildren("*", nameof(MeshInstance3D), true, false).Append(blade).OfType<MeshInstance3D>())
        {
            Transform3D into = mesh == blade ? Transform3D.Identity : blade.GlobalTransform.AffineInverse() * mesh.GlobalTransform;
            Aabb box = into * mesh.GetAabb();
            // Les armes sortent de Blender debout : leur longueur suit Y.
            if (box.End.Y > far.Y)
            {
                far = new Vector3(0f, box.End.Y, 0f);
            }
        }

        return far;
    }
}
