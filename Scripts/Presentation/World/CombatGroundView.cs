using System.Collections.Generic;
using Godot;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Hex;

namespace Isekai.Presentation.World;

/// <summary>
/// Affiche ce que le combat fait au sol (§7.14) : flammes, plaques de glace, toiles, cendre.
/// Enfant de la carte de combat ; un petit nœud par case transformée.
/// </summary>
public partial class CombatGroundView : Node3D
{
    private static readonly Color Ash = new(0.09f, 0.075f, 0.07f);
    private static readonly Color Ember = new(1f, 0.36f, 0.08f);
    private static readonly Color Frost = new(0.42f, 0.74f, 1f);
    private static readonly Color Silk = new(0.93f, 0.95f, 1f, 0.85f);

    private readonly HexGridView _grid;
    private readonly Dictionary<HexCoord, Node3D> _patches = new();
    private readonly HashSet<HexCoord> _burnt = new();
    private readonly float _radius;

    public CombatGroundView(HexGridView grid)
    {
        _grid = grid;
        _radius = grid.Layout.CircumRadius;
        Name = "Ground";
    }

    /// <summary>Le sol d'une case a changé.</summary>
    public void Show(HexCoord cell, GroundKind kind)
    {
        bool wasBurning = false;
        if (_patches.Remove(cell, out Node3D? old))
        {
            wasBurning = old.HasMeta("fire");
            Fade(old);
        }

        if (kind == GroundKind.None)
        {
            if (wasBurning && _burnt.Add(cell))
            {
                Place(cell, Plate(0.93f, 0.012f, Ash, 0.72f));
            }

            return;
        }

        Node3D patch = kind switch
        {
            GroundKind.Fire => Fire(),
            GroundKind.Ice => Ice(cell),
            _ => Web(),
        };
        Place(cell, patch);
        _patches[cell] = patch;
        // La case se transforme sous les yeux : elle grandit depuis son centre.
        patch.Scale = new Vector3(0.2f, 1f, 0.2f);
        patch.CreateTween().TweenProperty(patch, "scale", Vector3.One, 0.28).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
    }

    private void Place(HexCoord cell, Node3D node)
    {
        AddChild(node);
        node.GlobalPosition = _grid.CellToWorld(cell) + (Vector3.Up * 0.015f);
    }

    private static void Fade(Node3D node)
    {
        foreach (Node child in node.GetChildren())
        {
            if (child is CpuParticles3D particles)
            {
                particles.Emitting = false;
            }
        }

        Tween tween = node.CreateTween();
        tween.TweenProperty(node, "scale", new Vector3(0.05f, 1f, 0.05f), 0.35);
        tween.TweenCallback(Callable.From(node.QueueFree));
    }

    private Node3D Fire()
    {
        var node = new Node3D();
        node.SetMeta("fire", true);
        node.AddChild(Plate(0.93f, 0.014f, Ember, 0.42f));
        CpuParticles3D flames = LampView.Flames(_radius * 0.55f, 1.9f);
        // Aplaties au sol : la case entière brûle, sans cacher celui qui s'y trouve.
        flames.EmissionShape = CpuParticles3D.EmissionShapeEnum.Box;
        flames.EmissionBoxExtents = new Vector3(_radius * 0.55f, 0.02f, _radius * 0.55f);
        flames.Amount = 26;
        flames.Position = Vector3.Up * 0.08f;
        node.AddChild(flames);
        node.AddChild(new OmniLight3D { LightColor = new Color(1f, 0.5f, 0.18f), LightEnergy = 0.9f, OmniRange = 2.6f, Position = Vector3.Up * 0.7f });
        return node;
    }

    private Node3D Ice(HexCoord cell)
    {
        var node = new Node3D();
        bool water = _grid.Map.TryGet(cell, out HexCell content) && content.Terrain == HexTerrain.Water;
        node.AddChild(Plate(0.97f, water ? 0.07f : 0.03f, Frost, water ? 0.95f : 0.72f));

        // Quelques éclats dressés au bord : la case se reconnaît aussi sans la couleur.
        for (int i = 0; i < 4; i++)
        {
            float angle = Mathf.Tau * ((i / 4f) + (((cell.Q * 7) + (cell.R * 3)) % 5 * 0.07f));
            float height = 0.16f + (0.05f * (i % 3));
            node.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0f, BottomRadius = 0.07f, Height = height, RadialSegments = 4, Rings = 1, Material = Matte(Frost.Lightened(0.35f), 0.95f) },
                Position = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * _radius * 0.7f + (Vector3.Up * height * 0.45f),
                RotationDegrees = new Vector3(14f * (i % 2 == 0 ? 1 : -1), i * 40f, 10f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            });
        }

        return node;
    }

    /// <summary>Toile d'araignée : six rayons et trois tours de fil, en rubans posés au sol.</summary>
    private Node3D Web()
    {
        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        float reach = _radius * 0.92f;
        Vector3 Corner(int i, float ratio)
        {
            float angle = Mathf.DegToRad((60f * i) + 30f);
            return new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * reach * ratio;
        }

        void Thread(Vector3 from, Vector3 to, float width)
        {
            Vector3 side = (to - from).Cross(Vector3.Up).Normalized() * width * 0.5f;
            foreach (Vector3 point in new[] { from - side, to - side, to + side, from - side, to + side, from + side })
            {
                tool.SetNormal(Vector3.Up);
                tool.AddVertex(point);
            }
        }

        for (int i = 0; i < 6; i++)
        {
            Thread(Vector3.Zero, Corner(i, 1f), 0.035f);
            foreach (float ring in new[] { 0.32f, 0.6f, 0.88f })
            {
                // Le fil pend un peu vers le centre entre deux rayons.
                Vector3 sag = (Corner(i, ring) + Corner(i + 1, ring)) * 0.5f * 0.86f;
                Thread(Corner(i, ring), sag, 0.028f);
                Thread(sag, Corner(i + 1, ring), 0.028f);
            }
        }

        var node = new Node3D();
        node.AddChild(new MeshInstance3D { Mesh = tool.Commit(), MaterialOverride = Matte(Silk, Silk.A), Position = Vector3.Up * 0.02f, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        return node;
    }

    private MeshInstance3D Plate(float ratio, float height, Color color, float alpha) => new()
    {
        Mesh = new CylinderMesh { TopRadius = _radius * ratio, BottomRadius = _radius * ratio, Height = height, RadialSegments = 6, Rings = 1, Material = Matte(color, alpha) },
        CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
    };

    private static StandardMaterial3D Matte(Color color, float alpha) => new()
    {
        AlbedoColor = color with { A = alpha },
        Transparency = alpha < 1f ? BaseMaterial3D.TransparencyEnum.Alpha : BaseMaterial3D.TransparencyEnum.Disabled,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        Roughness = 0.8f,
    };
}
