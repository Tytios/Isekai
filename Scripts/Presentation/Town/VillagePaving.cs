using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Presentation.World;
using Isekai.Simulation.Town;

namespace Isekai.Presentation.Town;

/// <summary>Les pavés d'un village (<see cref="VillagePlan"/>) : de vraies pierres posées sur le sol, en un seul lot.</summary>
public static class VillagePaving
{
    private static readonly Color Stone = new(0.44f, 0.42f, 0.40f);

    public static MultiMeshInstance3D Build(VillagePlan plan, int seed)
    {
        var random = new System.Random(seed);
        List<Transform3D> stones = plan.Pave(seed).Select(paver =>
        {
            // Chaque pierre penche un peu : la lumière accroche chacune différemment.
            Basis basis = new Basis(Vector3.Up, -paver.Angle)
                * new Basis(Vector3.Right, Mathf.DegToRad(random.NextSingle() * 4f - 2f))
                * new Basis(Vector3.Back, Mathf.DegToRad(random.NextSingle() * 4f - 2f));
            return new Transform3D(basis.ScaledLocal(new Vector3(paver.Size.X, 1f, paver.Size.Y)), new Vector3(paver.Position.X, random.NextSingle() * 0.025f, paver.Position.Y));
        }).ToList();

        MultiMeshInstance3D paving = WorldTerrain.Batch("Paving", BuildStone(), stones, shadows: false);
        var material = new ShaderMaterial { Shader = GD.Load<Shader>("res://Assets/Shaders/world_prop.gdshader") };
        material.SetShaderParameter("tint", Stone);
        material.SetShaderParameter("surface_roughness", 0.85f);
        paving.MaterialOverride = material;
        return paving;
    }

    /// <summary>Un pavé d'un mètre de côté : dessus irrégulier, bords biseautés, enfoncé dans la terre.</summary>
    private static ArrayMesh BuildStone()
    {
        Vector3[] top = { new(-0.43f, 0.05f, -0.40f), new(0.40f, 0.05f, -0.43f), new(0.44f, 0.05f, 0.39f), new(-0.40f, 0.05f, 0.43f) };
        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            Vector3 normal = (c - a).Cross(b - a).Normalized();
            foreach (Vector3 point in new[] { a, b, c, a, c, d })
            {
                tool.SetNormal(normal);
                tool.AddVertex(point);
            }
        }

        Quad(top[0], top[1], top[2], top[3]);
        for (int i = 0; i < 4; i++)
        {
            Vector3 a = top[i], b = top[(i + 1) % 4];
            Vector3 Foot(Vector3 p) => new(Mathf.Sign(p.X) * 0.5f, -0.08f, Mathf.Sign(p.Z) * 0.5f);
            Quad(b, a, Foot(a), Foot(b));
        }

        return tool.Commit();
    }
}
