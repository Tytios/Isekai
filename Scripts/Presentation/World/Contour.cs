using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Isekai.Presentation.World;

/// <summary>Ce que promet le contour, par sa couleur (charte graphique).</summary>
public enum ContourKind
{
    /// <summary>À ramasser : Or.</summary>
    Collect,

    /// <summary>À qui parler, à utiliser : Halo.</summary>
    Use,

    /// <summary>À combattre : Braise.</summary>
    Attack,
}

/// <summary>
/// Souligne d'un trait les objets avec lesquels on peut interagir. Fin quand l'objet est seulement
/// à proximité ; épais et animé quand la touche « interagir » agira sur lui.
/// </summary>
/// <remarks>
/// Chaque maillage reçoit une coque : le même maillage, aux normales lissées. Nos modèles sont à
/// facettes, chaque arête y a plusieurs normales ; gonflés tels quels, ils s'ouvriraient aux arêtes.
/// La coque garde les os : elle suit les personnages animés.
/// </remarks>
public sealed class Contour
{
    private const string ShellName = "Contour";
    private static readonly Dictionary<Mesh, ArrayMesh> Shells = new();
    private static readonly Dictionary<(ContourKind Kind, bool Strong), ShaderMaterial> Materials = new();

    private Dictionary<Node3D, (ContourKind Kind, bool Strong)> _shown = new();

    /// <summary>Remplace tous les contours affichés par ceux-ci.</summary>
    public void Show(Dictionary<Node3D, (ContourKind Kind, bool Strong)> wanted)
    {
        if (Cameras.FilmCamera.HidesInterface)
        {
            return;
        }

        foreach (Node3D gone in _shown.Keys.Where(n => !wanted.ContainsKey(n)))
        {
            // L'objet a pu disparaître entre-temps (cueilli, vaincu).
            if (GodotObject.IsInstanceValid(gone))
            {
                Remove(gone);
            }
        }

        foreach ((Node3D node, (ContourKind Kind, bool Strong) look) in wanted)
        {
            if (!_shown.TryGetValue(node, out (ContourKind Kind, bool Strong) before) || before != look)
            {
                Draw(node, MaterialOf(look.Kind, look.Strong));
            }
        }

        _shown = wanted;
    }

    public void Clear() => Show(new());

    /// <summary>Nombre d'objets soulignés (sondes).</summary>
    public int Count => _shown.Count;

    private static void Draw(Node3D root, Material material)
    {
        foreach (MeshInstance3D mesh in Meshes(root).Where(m => m.Name != ShellName && m.Mesh is not null).ToList())
        {
            if (mesh.GetNodeOrNull<MeshInstance3D>(ShellName) is not { } shell)
            {
                shell = new MeshInstance3D { Name = ShellName, Mesh = ShellOf(mesh.Mesh), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Skin = mesh.Skin };
                mesh.AddChild(shell);
                if (mesh.Skin is not null && mesh.GetNodeOrNull(mesh.Skeleton) is { } skeleton)
                {
                    shell.Skeleton = shell.GetPathTo(skeleton);
                }

                // Un bâtiment contre la caméra se dissout, pas son contour : il remplirait l'écran d'un panneau lumineux.
                Vector3 size = mesh.Mesh!.GetAabb().Size * mesh.GlobalBasis.Scale;
                float reach = new Vector2(size.X, size.Z).Length() / 2f;
                shell.VisibilityRangeBegin = reach > 2.5f ? reach + 3f : 0f;
            }

            shell.MaterialOverride = material;
        }
    }

    private static void Remove(Node3D root)
    {
        foreach (MeshInstance3D shell in Meshes(root).Where(m => m.Name == ShellName).ToList())
        {
            // Détaché tout de suite : un nouveau contour peut être demandé avant la libération.
            shell.GetParent().RemoveChild(shell);
            shell.QueueFree();
        }
    }

    private static IEnumerable<MeshInstance3D> Meshes(Node3D root)
        => root.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>().Concat(root is MeshInstance3D self ? new[] { self } : System.Array.Empty<MeshInstance3D>());

    private static ShaderMaterial MaterialOf(ContourKind kind, bool strong)
    {
        if (!Materials.TryGetValue((kind, strong), out ShaderMaterial? material))
        {
            material = new ShaderMaterial { Shader = GD.Load<Shader>("res://Assets/Shaders/contour.gdshader") };
            material.SetShaderParameter("tint", kind switch
            {
                ContourKind.Collect => new Color(1f, 0.784f, 0.341f),
                ContourKind.Attack => new Color(1f, 0.302f, 0.369f),
                _ => new Color(0.498f, 0.816f, 1f),
            });
            material.SetShaderParameter("width", strong ? 4f : 2f);
            material.SetShaderParameter("energy", strong ? 1.6f : 0.75f);
            material.SetShaderParameter("pulse", strong ? 1f : 0f);
            Materials[(kind, strong)] = material;
        }

        return material;
    }

    private static ArrayMesh ShellOf(Mesh mesh)
    {
        if (Shells.TryGetValue(mesh, out ArrayMesh? shell))
        {
            return shell;
        }

        // La sortie d'un donjon n'a que des faces tournées vers la salle : gonflées, elles deviendraient de grands panneaux
        // blancs vues de derrière. On n'y souligne que la porte.
        // Même point, même normale, quels que soient la facette et le matériau.
        static Vector3I Key(Vector3 v) => new(Mathf.RoundToInt(v.X * 2000f), Mathf.RoundToInt(v.Y * 2000f), Mathf.RoundToInt(v.Z * 2000f));
        bool Is(int surface, string kind) => mesh.SurfaceGetMaterial(surface)?.ResourceName.StartsWith(kind, System.StringComparison.Ordinal) == true;
        List<int> all = Enumerable.Range(0, mesh.GetSurfaceCount()).ToList();
        List<int> kept = all.Any(i => Is(i, "paroi")) ? all.Where(i => Is(i, "porte")).ToList() : all;
        var surfaces = kept.Select(mesh.SurfaceGetArrays).ToList();
        var normals = new Dictionary<Vector3I, HashSet<Vector3I>>();
        foreach (Godot.Collections.Array surface in surfaces)
        {
            Vector3[] points = surface[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            Vector3[] directions = surface[(int)Mesh.ArrayType.Normal].AsVector3Array();
            for (int i = 0; i < directions.Length; i++)
            {
                if (!normals.TryGetValue(Key(points[i]), out HashSet<Vector3I>? around))
                {
                    normals[Key(points[i])] = around = new HashSet<Vector3I>();
                }

                // Une facette découpée en plusieurs triangles ne compte qu'une fois.
                around.Add((Vector3I)(directions[i] * 50f).Round());
            }
        }

        var smooth = normals.ToDictionary(n => n.Key, n => n.Value.Aggregate(Vector3.Zero, (sum, d) => sum + d).Normalized());
        shell = new ArrayMesh();
        foreach (Godot.Collections.Array surface in surfaces)
        {
            Vector3[] points = surface[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = points;
            arrays[(int)Mesh.ArrayType.Normal] = points.Select(p => smooth.TryGetValue(Key(p), out Vector3 n) && n != Vector3.Zero ? n : Vector3.Up).ToArray();
            arrays[(int)Mesh.ArrayType.Index] = surface[(int)Mesh.ArrayType.Index];
            arrays[(int)Mesh.ArrayType.Bones] = surface[(int)Mesh.ArrayType.Bones];
            arrays[(int)Mesh.ArrayType.Weights] = surface[(int)Mesh.ArrayType.Weights];
            bool eight = surface[(int)Mesh.ArrayType.Weights].AsFloat32Array().Length >= points.Length * 8 && points.Length > 0;
            shell.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays, flags: eight ? Mesh.ArrayFormat.FlagUse8BoneWeights : 0);
        }

        Shells[mesh] = shell;
        return shell;
    }
}
