using System.Collections.Generic;
using Godot;

namespace Isekai.Presentation.World;

/// <summary>
/// Le petit décor du sol : brins d'herbe, fleurs, feuilles mortes, cailloux. Des formes de quelques triangles, semées par
/// milliers et dessinées d'un seul envoi par lot (« world_detail.gdshader »). Partagé par le monde et le terrain de combat.
/// </summary>
public static class GroundDetail
{
    /// <summary>Jusqu'où l'on en voit autour du héros, en mètres.</summary>
    public const float Reach = 42f;

    /// <summary>Blanc cassé, jaune paille, mauve.</summary>
    public static readonly Color[] Petals = { new(0.52f, 0.50f, 0.42f), new(0.56f, 0.38f, 0.07f), new(0.30f, 0.16f, 0.42f) };

    public static readonly Color[] DeadLeaves = { new(0.22f, 0.10f, 0.03f), new(0.26f, 0.17f, 0.05f), new(0.13f, 0.07f, 0.035f) };

    // Construits une fois pour toutes, gardés pour toute la partie.
    private static ArrayMesh? _blades, _flower, _leaf, _pebble;

    public static ArrayMesh Blades => _blades ??= MakeBlades();

    public static ArrayMesh Flower => _flower ??= MakeFlower();

    public static ArrayMesh Leaf => _leaf ??= Shape(new[]
    {
        (new Vector3(-0.07f, 0f, 0f), 0f, 0.3f), (new Vector3(0f, 0.015f, 0.05f), 0f, 0.3f), (new Vector3(0.09f, 0f, 0f), 0f, 0.3f),
        (new Vector3(-0.07f, 0f, 0f), 0f, 0.3f), (new Vector3(0.09f, 0f, 0f), 0f, 0.3f), (new Vector3(0f, 0.015f, -0.05f), 0f, 0.3f),
    });

    public static ArrayMesh Pebble => _pebble ??= MakePebble();

    /// <summary>Ajoute un exemplaire : sa place (douze nombres) et sa couleur (quatre), au format de la carte graphique.</summary>
    public static void Add(List<float> into, Transform3D at, Color tone)
    {
        foreach ((Vector3 row, float origin) in new[] { (at.Basis.Row0, at.Origin.X), (at.Basis.Row1, at.Origin.Y), (at.Basis.Row2, at.Origin.Z) })
        {
            into.Add(row.X);
            into.Add(row.Y);
            into.Add(row.Z);
            into.Add(origin);
        }

        into.Add(tone.R);
        into.Add(tone.G);
        into.Add(tone.B);
        into.Add(1f);
    }

    public static MultiMeshInstance3D Batch(string name, Mesh mesh, float[] places, Material material) => new()
    {
        Name = name,
        Multimesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = mesh, InstanceCount = places.Length / 16, Buffer = places },
        MaterialOverride = material,
        CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
    };

    /// <summary>Six brins en éventail : larges au pied, l'un plus haut que l'autre.</summary>
    private static ArrayMesh MakeBlades()
    {
        var points = new List<(Vector3, float, float)>();
        for (int i = 0; i < 6; i++)
        {
            float angle = (i / 6f * Mathf.Tau) + ((i % 2) * 0.5f), rise = 0.20f + (0.055f * (i * 5 % 4));
            var outward = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            Vector3 side = new Vector3(-outward.Z, 0f, outward.X) * 0.028f;
            Vector3 foot = outward * (0.05f + (0.07f * (i % 3)));
            points.Add((foot - side, 0f, 0f));
            points.Add((foot + (outward * (0.07f + (0.03f * (i % 3)))) + (Vector3.Up * rise), 0f, 1f));
            points.Add((foot + side, 0f, 0f));
        }

        return Shape(points);
    }

    /// <summary>Une tige fine et cinq pétales pointus, ouverts vers le ciel.</summary>
    private static ArrayMesh MakeFlower()
    {
        var points = new List<(Vector3, float, float)>();
        Vector3 heart = Vector3.Up * 0.30f;
        foreach (Vector3 side in new[] { Vector3.Right * 0.012f, Vector3.Back * 0.012f })
        {
            points.Add((-side, 1f, 0f));
            points.Add((heart, 1f, 0.6f));
            points.Add((side, 1f, 0f));
        }

        for (int i = 0; i < 5; i++)
        {
            float angle = i / 5f * Mathf.Tau;
            Vector3 Out(float turn, float far, float up) => heart + new Vector3(Mathf.Cos(angle + turn) * far, up, Mathf.Sin(angle + turn) * far);
            points.Add((heart, 0f, 0.1f));
            points.Add((Out(-0.5f, 0.05f, 0.022f), 0f, 0.55f));
            points.Add((Out(0f, 0.085f, 0.03f), 0f, 0.8f));
            points.Add((heart, 0f, 0.1f));
            points.Add((Out(0f, 0.085f, 0.03f), 0f, 0.8f));
            points.Add((Out(0.5f, 0.05f, 0.022f), 0f, 0.55f));
        }

        return Shape(points);
    }

    /// <summary>Un caillou : une pyramide basse à cinq pans, un peu de travers.</summary>
    private static ArrayMesh MakePebble()
    {
        var points = new List<(Vector3, float, float)>();
        Vector3 Rim(int i) => new Vector3(Mathf.Cos(i * Mathf.Tau / 5f), 0f, Mathf.Sin(i * Mathf.Tau / 5f)) * (0.09f + (0.02f * (i % 5 * 3 % 4)));
        Vector3 Top(int i) => (Rim(i) * 0.55f) + new Vector3(0.012f, 0.07f, -0.008f);
        for (int i = 0; i < 5; i++)
        {
            foreach (Vector3 point in new[] { Rim(i), Top(i), Rim(i + 1), Rim(i + 1), Top(i), Top(i + 1), Top(i), new Vector3(0.01f, 0.082f, 0f), Top(i + 1) })
            {
                points.Add((point, 2f, 0f));
            }
        }

        return Shape(points);
    }

    private static ArrayMesh Shape(IReadOnlyList<(Vector3 At, float Kind, float Height)> points)
    {
        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        foreach ((Vector3 at, float kind, float height) in points)
        {
            // Sans groupe de lissage : chaque facette garde sa normale.
            tool.SetSmoothGroup(uint.MaxValue);
            tool.SetUV(new Vector2(kind, height));
            tool.AddVertex(at);
        }

        tool.GenerateNormals();
        return tool.Commit();
    }
}
