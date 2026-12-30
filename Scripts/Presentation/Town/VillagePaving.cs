using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Presentation.World;
using Isekai.Simulation.Town;

namespace Isekai.Presentation.Town;

/// <summary>Les pavés d'un village (<see cref="VillagePlan"/>) : de vraies pierres posées sur le sol, en un seul lot.</summary>
public static class VillagePaving
{
    private static readonly Color Tint = new(0.44f, 0.42f, 0.40f);
    private static ArrayMesh? _stone;

    /// <summary>La pierre elle-même, partagée par les villages et les routes.</summary>
    public static ArrayMesh Stone => _stone ??= BuildStone();

    public static MultiMeshInstance3D Build(VillagePlan plan, int seed)
    {
        MultiMeshInstance3D paving = WorldTerrain.Batch("Paving", Stone, Lay(plan.Pave(seed), seed, _ => (0f, Vector3.Up)), shadows: false);
        paving.MaterialOverride = Dress(new ShaderMaterial { Shader = GD.Load<Shader>("res://Assets/Shaders/world_prop.gdshader") });
        return paving;
    }

    /// <summary>La couleur des pavés, sur une matière du décor.</summary>
    public static ShaderMaterial Dress(ShaderMaterial material)
    {
        material.SetShaderParameter("tint", Tint);
        material.SetShaderParameter("surface_roughness", 0.85f);
        return material;
    }

    /// <summary>Où va chaque pierre. Chacune penche un peu : la lumière les accroche différemment.</summary>
    /// <param name="pavers">Les pavés tracés.</param>
    /// <param name="seed">Même graine, mêmes penchants.</param>
    /// <param name="ground">Hauteur et pente du sol en un point.</param>
    public static List<Transform3D> Lay(IEnumerable<Paver> pavers, int seed, System.Func<System.Numerics.Vector2, (float Height, Vector3 Up)> ground)
    {
        var random = new System.Random(seed);
        return pavers.Select(paver =>
        {
            (float height, Vector3 up) = ground(paver.Position);
            Basis basis = new Basis(new Quaternion(Vector3.Up, up))
                * new Basis(Vector3.Up, -paver.Angle)
                * new Basis(Vector3.Right, Mathf.DegToRad(random.NextSingle() * 4f - 2f))
                * new Basis(Vector3.Back, Mathf.DegToRad(random.NextSingle() * 4f - 2f));
            return new Transform3D(basis.ScaledLocal(new Vector3(paver.Size.X, 1f, paver.Size.Y)), new Vector3(paver.Position.X, height + (random.NextSingle() * 0.025f), paver.Position.Y));
        }).ToList();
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
