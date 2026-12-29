using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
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
/// Lire un maillage dans la carte graphique et lisser ses normales prend jusqu'à deux images : les coques courantes se
/// préparent pendant le chargement (<see cref="Prepare"/>), les autres à côté, et leur contour arrive un instant plus tard.
/// </remarks>
public sealed class Contour
{
    private const string ShellName = "Contour";
    private static readonly Dictionary<Mesh, ArrayMesh> Shells = new();
    private static readonly Dictionary<Mesh, Task<List<(Godot.Collections.Array Surface, Vector3[] Normals)>>> Drafts = new();
    private static ulong _lastRead;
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

        var late = new List<Node3D>();
        foreach ((Node3D node, (ContourKind Kind, bool Strong) look) in wanted)
        {
            if ((!_shown.TryGetValue(node, out (ContourKind Kind, bool Strong) before) || before != look)
                && !Draw(node, MaterialOf(look.Kind, look.Strong)))
            {
                late.Add(node);
            }
        }

        // Une coque manque encore : on redemandera à la prochaine image.
        late.ForEach(n => wanted.Remove(n));
        _shown = wanted;
    }

    public void Clear() => Show(new());

    /// <summary>Nombre d'objets soulignés (sondes).</summary>
    public int Count => _shown.Count;

    /// <summary>Prépare d'avance les coques de ces objets, sous l'écran de chargement.</summary>
    /// <returns>Combien de maillages n'étaient pas encore prêts.</returns>
    public static int Prepare(IEnumerable<Node3D> roots)
    {
        _ = MaterialOf(ContourKind.Collect, false);
        List<Mesh> missing = roots.SelectMany(Meshes).Where(m => m.Name != ShellName && m.Mesh is not null).Select(m => m.Mesh).Distinct().Where(m => !Shells.ContainsKey(m)).ToList();
        missing.ForEach(m => Drafts[m] = Smooth(m));
        missing.ForEach(m => Finish(m, Drafts[m].Result));
        return missing.Count;
    }

    /// <returns>Faux si une coque n'est pas encore prête.</returns>
    private static bool Draw(Node3D root, Material material)
    {
        bool complete = true;
        foreach (MeshInstance3D mesh in Meshes(root).Where(m => m.Name != ShellName && m.Mesh is not null).ToList())
        {
            if (mesh.GetNodeOrNull<MeshInstance3D>(ShellName) is not { } shell)
            {
                if (ShellOf(mesh.Mesh!) is not { } hull)
                {
                    complete = false;
                    continue;
                }

                shell = new MeshInstance3D { Name = ShellName, Mesh = hull, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Skin = mesh.Skin };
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

        return complete;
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

    /// <summary>La coque de ce maillage, ou <c>null</c> le temps de la préparer : une seule lecture par image.</summary>
    private static ArrayMesh? ShellOf(Mesh mesh)
    {
        if (Shells.TryGetValue(mesh, out ArrayMesh? shell))
        {
            return shell;
        }

        if (Drafts.TryGetValue(mesh, out var draft))
        {
            return draft.IsCompleted ? Finish(mesh, draft.Result) : null;
        }

        if (_lastRead != Engine.GetProcessFrames())
        {
            _lastRead = Engine.GetProcessFrames();
            Drafts[mesh] = Smooth(mesh);
        }

        return null;
    }

    /// <summary>Lit le maillage, puis lisse ses normales sur un autre fil.</summary>
    private static Task<List<(Godot.Collections.Array Surface, Vector3[] Normals)>> Smooth(Mesh mesh)
    {
        // La sortie d'un donjon n'a que des faces tournées vers la salle : gonflées, elles deviendraient de grands panneaux
        // blancs vues de derrière. On n'y souligne que la porte.
        bool Is(int surface, string kind) => mesh.SurfaceGetMaterial(surface)?.ResourceName.StartsWith(kind, System.StringComparison.Ordinal) == true;
        List<int> all = Enumerable.Range(0, mesh.GetSurfaceCount()).ToList();
        List<int> kept = all.Any(i => Is(i, "paroi")) ? all.Where(i => Is(i, "porte")).ToList() : all;
        List<Godot.Collections.Array> surfaces = kept.Select(mesh.SurfaceGetArrays).ToList();
        List<(Vector3[] Points, Vector3[] Directions)> read = surfaces.Select(s => (s[(int)Mesh.ArrayType.Vertex].AsVector3Array(), s[(int)Mesh.ArrayType.Normal].AsVector3Array())).ToList();
        return Task.Run(() =>
        {
            // Même point, même normale, quels que soient la facette et le matériau.
            static Vector3I Key(Vector3 v) => new(Mathf.RoundToInt(v.X * 2000f), Mathf.RoundToInt(v.Y * 2000f), Mathf.RoundToInt(v.Z * 2000f));
            var normals = new Dictionary<Vector3I, HashSet<Vector3I>>();
            foreach ((Vector3[] points, Vector3[] directions) in read)
            {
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
            return surfaces.Zip(read, (surface, r) => (surface, r.Points.Select(p => smooth.TryGetValue(Key(p), out Vector3 n) && n != Vector3.Zero ? n : Vector3.Up).ToArray())).ToList();
        });
    }

    private static ArrayMesh Finish(Mesh mesh, List<(Godot.Collections.Array Surface, Vector3[] Normals)> draft)
    {
        var shell = new ArrayMesh();
        foreach ((Godot.Collections.Array surface, Vector3[] normals) in draft)
        {
            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = surface[(int)Mesh.ArrayType.Vertex];
            arrays[(int)Mesh.ArrayType.Normal] = normals;
            arrays[(int)Mesh.ArrayType.Index] = surface[(int)Mesh.ArrayType.Index];
            arrays[(int)Mesh.ArrayType.Bones] = surface[(int)Mesh.ArrayType.Bones];
            arrays[(int)Mesh.ArrayType.Weights] = surface[(int)Mesh.ArrayType.Weights];
            bool eight = surface[(int)Mesh.ArrayType.Weights].AsFloat32Array().Length >= normals.Length * 8 && normals.Length > 0;
            shell.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays, flags: eight ? Mesh.ArrayFormat.FlagUse8BoneWeights : 0);
        }

        Drafts.Remove(mesh);
        return Shells[mesh] = shell;
    }
}
