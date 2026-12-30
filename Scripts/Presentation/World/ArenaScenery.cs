using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Simulation.Hex;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>
/// Ce qui fait d'un terrain de combat l'endroit où l'on se tenait : l'herbe du lieu au bord des cases, et le pays en
/// silhouette autour. Rien ici ne se joue : ni obstacle, ni couverture.
/// </summary>
public static class ArenaScenery
{
    private const string Nature = "res://Assets/Models/Generated/nature/";
    /// <summary>Les arbres de l'horizon, lus d'avance avec les tuiles.</summary>
    public static readonly string[] Trees = { Nature + "pine_a.glb", Nature + "pine_b.glb", Nature + "broadleaf_a.glb" };

    /// <summary>Des rochers, vus à l'échelle d'une montagne.</summary>
    public static readonly string[] Hills = { Nature + "rock_a.glb", Nature + "rock_c.glb", Nature + "rock_d.glb" };

    private static readonly Color Night = new(0.006f, 0.010f, 0.022f);

    /// <summary>Touffes au bord des cases d'herbe ; le milieu reste nu, c'est là qu'on lit la case et qu'on se tient.</summary>
    public static void Sow(HexGridView arena, HexMap map, int radius, Color tone, Foliage foliage)
    {
        int count = foliage switch { Foliage.None => 0, Foliage.Sparse => 9, _ => 24 };
        if (count == 0)
        {
            return;
        }

        List<float> blades = new(), flowers = new();
        foreach (HexCoord cell in map.Coords.Where(c => c.DistanceTo(HexCoord.Zero) <= radius && map[c] is { Terrain: HexTerrain.Grass, Feature: HexFeature.None or HexFeature.Stump }))
        {
            Vector3 center = arena.ToLocal(arena.CellToWorld(cell));
            for (int i = 0; i < count; i++)
            {
                uint hash = ProceduralTerrain.Hash((cell.Q * 97) + i, (cell.R * 89) - i, 641);
                float Share(int shift) => ((hash >> shift) & 0xFF) / 255f;
                float angle = Share(0) * Mathf.Tau, size = Mathf.Lerp(0.8f, 1.25f, Share(16));
                var at = center + (new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * Mathf.Lerp(0.66f, 0.95f, Share(8)) * arena.Layout.CircumRadius);
                var place = new Transform3D(new Basis(Vector3.Up, Share(24) * Mathf.Tau).Scaled(new Vector3(size, size * 0.8f, size)), at);
                bool bloom = foliage == Foliage.Full && i % 12 == 0 && Share(4) > 0.6f;
                GroundDetail.Add(bloom ? flowers : blades, place, bloom ? GroundDetail.Petals[(int)(hash >> 20) % 3] : tone * (1.05f + (0.45f * Share(12))));
            }
        }

        var material = new ShaderMaterial { Shader = GD.Load<Shader>("res://Assets/Shaders/world_detail.gdshader") };
        material.SetShaderParameter("reach", 400f);
        arena.RegisterFog(material);
        foreach ((string name, ArrayMesh mesh, List<float> places) in new[] { ("Lawn", GroundDetail.Blades, blades), ("Flowers", GroundDetail.Flower, flowers) })
        {
            if (places.Count > 0)
            {
                arena.AddChild(GroundDetail.Batch(name, mesh, places.ToArray(), material));
            }
        }
    }

    /// <summary>
    /// Le pays alentour : un sol qui passe de la nuit du bord à la brume du lointain, et trois rangées de silhouettes,
    /// plus claires à mesure qu'elles s'éloignent.
    /// </summary>
    /// <param name="arena">Le terrain.</param>
    /// <param name="edge">Où finit le décor, en mètres.</param>
    /// <param name="mist">Couleur du lointain à cette heure.</param>
    /// <param name="wooded">En forêt : des arbres serrés ; ailleurs, des collines et quelques arbres.</param>
    /// <param name="seed">Un même lieu garde son horizon.</param>
    public static void Horizon(HexGridView arena, float edge, Color mist, bool wooded, int seed)
    {
        const int sides = 48;
        (float Far, float Light)[] rings = { (edge - 3f, 0f), (edge + 8f, 0.10f), (edge + 30f, 0.55f), (edge + 130f, 1f) };
        var ground = new SurfaceTool();
        ground.Begin(Mesh.PrimitiveType.TriangleStrip);
        for (int ring = 0; ring < rings.Length - 1; ring++)
        {
            for (int i = 0; i <= sides; i++)
            {
                float angle = i / (float)sides * Mathf.Tau;
                foreach ((float far, float light) in new[] { rings[ring], rings[ring + 1] })
                {
                    ground.SetColor(Night.Lerp(mist, light));
                    ground.AddVertex(new Vector3(Mathf.Cos(angle) * far, -0.25f, Mathf.Sin(angle) * far));
                }
            }
        }

        arena.AddChild(new MeshInstance3D { Name = "FarGround", Mesh = ground.Commit(), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, MaterialOverride = FarGround });

        for (int row = 0; row < 3; row++)
        {
            float distance = edge + 5f + (row * 11f);
            Row(row, distance, Night.Lerp(mist, 0.14f + (0.24f * row)));
        }

        void Row(int row, float distance, Color color)
        {
            StandardMaterial3D ink = Inks[row];
            ink.AlbedoColor = color.LinearToSrgb();
            var places = new Dictionary<string, List<Transform3D>>();
            int count = wooded ? 34 + (row * 12) : 15 + (row * 5);
            for (int i = 0; i < count; i++)
            {
                uint hash = ProceduralTerrain.Hash(i + (row * 131), seed, 2203);
                float Share(int shift) => ((hash >> shift) & 0xFF) / 255f;
                float angle = (i + Share(0)) / count * Mathf.Tau, far = distance + (Share(8) * 8f);
                bool hill = !wooded && i % 3 != 0;
                string model = hill ? Hills[(int)((hash >> 3) % (uint)Hills.Length)] : Trees[(int)((hash >> 5) % (uint)Trees.Length)];
                Vector3 size = hill ? new Vector3(9f + (9f * Share(16)), (3f + (6f * Share(24))) * (1f + (0.5f * row)), 7f) : Vector3.One * Mathf.Lerp(6f, 10f, Share(16));
                if (!places.TryGetValue(model, out List<Transform3D>? list))
                {
                    places[model] = list = new List<Transform3D>();
                }

                // Tournées vers le centre : une colline montre son flanc, pas sa tranche.
                list.Add(new Transform3D(new Basis(Vector3.Up, -angle + (Mathf.Pi / 2f)) * Basis.FromScale(size), new Vector3(Mathf.Cos(angle) * far, -0.6f, Mathf.Sin(angle) * far)));
            }

            foreach ((string model, List<Transform3D> list) in places)
            {
                if (HexGridView.LoadMesh(model) is not { } mesh)
                {
                    continue;
                }

                var many = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = mesh, InstanceCount = list.Count };
                for (int i = 0; i < list.Count; i++)
                {
                    many.SetInstanceTransform(i, list[i]);
                }

                arena.AddChild(new MultiMeshInstance3D { Name = $"Far{row}", Multimesh = many, MaterialOverride = ink, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
            }
        }
    }

    // Gardées d'un combat à l'autre : jetées, la carte graphique devrait les préparer à nouveau et l'image s'arrêterait.
    private static readonly StandardMaterial3D FarGround = Flat(vertexColors: true);
    private static readonly StandardMaterial3D[] Inks = { Flat(vertexColors: false), Flat(vertexColors: false), Flat(vertexColors: false) };

    private static StandardMaterial3D Flat(bool vertexColors) => new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        VertexColorUseAsAlbedo = vertexColors,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        DisableFog = true,
    };
}
