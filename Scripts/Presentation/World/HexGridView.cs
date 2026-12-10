using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Simulation.Hex;

namespace Isekai.Presentation.World;

/// <summary>
/// Affiche une zone de tuiles hexagonales (modèles KayKit) avec un décor, et la surbrillance
/// de la case survolée.
/// </summary>
/// <remarks>
/// <para>
/// Rendu : un <see cref="MultiMeshInstance3D"/> par modèle (herbe, eau, chaque arbre, chaque
/// rocher…). Une seule commande de dessin par modèle, quel que soit le nombre de tuiles :
/// c'est la base de la technique prévue pour les chunks (voir notes de conception §5).
/// </para>
/// <para>
/// Les tuiles KayKit respectent déjà la norme du projet (2 m d'un côté plat à l'autre,
/// « pointe en haut » selon Z, dessus à Y = 0) : elles se posent directement aux positions
/// données par <see cref="HexLayout"/>, sans conversion.
/// </para>
/// <para>
/// Provisoire : le terrain et le décor sont choisis ici par un hachage déterministe (même
/// case = même résultat à chaque lancement). Pour la vertical slice, la carte viendra d'un
/// modèle de monde dans <c>Isekai.Simulation</c> et de données <c>.tres</c>.
/// </para>
/// </remarks>
public partial class HexGridView : Node3D
{
    private const string HexPack = "res://Assets/Models/KayKit_MedievalHexagon/";
    private const string GrassTile = HexPack + "tiles/base/hex_grass.gltf";
    private const string WaterTile = HexPack + "tiles/base/hex_water.gltf";
    private const string Nature = HexPack + "decoration/nature/";

    // Décor posé sur l'herbe, avec sa part (en %) des cases d'herbe.
    private static readonly (string Path, int Percent)[] Decorations =
    {
        (Nature + "trees_A_large.gltf", 4),
        (Nature + "trees_A_medium.gltf", 5),
        (Nature + "trees_B_medium.gltf", 4),
        (Nature + "trees_A_small.gltf", 4),
        (Nature + "tree_single_A.gltf", 3),
        (Nature + "tree_single_B.gltf", 3),
        (Nature + "rock_single_A.gltf", 2),
        (Nature + "rock_single_C.gltf", 2),
        (Nature + "rock_single_E.gltf", 1),
        (Nature + "hills_A_trees.gltf", 1),
    };

    /// <summary>Rayon de la zone affichée, en cases autour de l'origine.</summary>
    [Export(PropertyHint.Range, "1,60")]
    public int Radius { get; set; } = 12;

    /// <summary>Rayon autour de l'origine laissé sans décor (place du héros).</summary>
    [Export(PropertyHint.Range, "0,10")]
    public int ClearRadius { get; set; } = 1;

    private readonly HexLayout _layout = HexLayout.Standard;
    private readonly HashSet<HexCoord> _cells = new();
    private MeshInstance3D _highlight = null!;

    /// <summary>Disposition utilisée pour convertir cases et positions.</summary>
    public HexLayout Layout => _layout;

    /// <summary>Hauteur du dessus des tuiles (Y), utile pour viser une case à la souris.</summary>
    public float TopY => 0f;

    public override void _Ready()
    {
        BuildWorld();
        _highlight = CreateHighlight();
        AddChild(_highlight);
        SetHighlight(null);
    }

    /// <summary>Vrai si la case fait partie de la zone affichée.</summary>
    public bool Contains(HexCoord hex) => _cells.Contains(hex);

    /// <summary>Position 3D du centre du dessus de la case.</summary>
    public Vector3 CellToWorld(HexCoord hex)
    {
        System.Numerics.Vector2 center = _layout.HexToWorld(hex);
        return new Vector3(center.X, TopY, center.Y);
    }

    /// <summary>Met en surbrillance la case donnée, ou retire la surbrillance si <c>null</c>.</summary>
    public void SetHighlight(HexCoord? hex)
    {
        if (hex is not { } cell || !Contains(cell))
        {
            _highlight.Visible = false;
            return;
        }

        _highlight.Position = CellToWorld(cell) + new Vector3(0f, 0.03f, 0f);
        _highlight.Visible = true;
    }

    private void BuildWorld()
    {
        List<HexCoord> cells = HexCoord.Range(HexCoord.Zero, Radius).ToList();
        _cells.UnionWith(cells);

        // Regroupe les positions par modèle, puis crée un MultiMesh par modèle.
        var placements = new Dictionary<string, List<Transform3D>>();

        void Place(string path, HexCoord cell, int rotationSteps)
        {
            if (!placements.TryGetValue(path, out List<Transform3D>? list))
            {
                list = new List<Transform3D>();
                placements[path] = list;
            }

            // Rotation par pas de 60° : le motif hexagonal reste aligné, mais le décor varie.
            var basis = new Basis(Vector3.Up, Mathf.DegToRad(60f * rotationSteps));
            list.Add(new Transform3D(basis, CellToWorld(cell)));
        }

        foreach (HexCoord cell in cells)
        {
            uint hash = Hash(cell);
            int rotation = (int)(hash >> 8) % 6;

            if (IsLake(cell))
            {
                Place(WaterTile, cell, 0);
                continue;
            }

            Place(GrassTile, cell, rotation);

            if (cell.DistanceTo(HexCoord.Zero) <= ClearRadius)
            {
                continue;
            }

            int roll = (int)(hash % 100);
            foreach ((string path, int percent) in Decorations)
            {
                if (roll < percent)
                {
                    Place(path, cell, rotation);
                    break;
                }

                roll -= percent;
            }
        }

        foreach ((string path, List<Transform3D> transforms) in placements)
        {
            Mesh? mesh = LoadMesh(path);
            if (mesh is null)
            {
                Core.Log.Error("World", $"Modèle introuvable ou sans maillage : {path}");
                continue;
            }

            var multiMesh = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                Mesh = mesh,
                InstanceCount = transforms.Count,
            };

            for (int i = 0; i < transforms.Count; i++)
            {
                multiMesh.SetInstanceTransform(i, transforms[i]);
            }

            AddChild(new MultiMeshInstance3D { Name = path.GetFile().GetBaseName(), Multimesh = multiMesh });
        }
    }

    /// <summary>Un petit lac provisoire, pour voir les tuiles d'eau.</summary>
    private static bool IsLake(HexCoord cell)
    {
        var lakeCenter = new HexCoord(5, -7);
        return cell.DistanceTo(lakeCenter) <= 1 || cell == new HexCoord(7, -8);
    }

    /// <summary>
    /// Récupère le maillage d'un modèle importé (.gltf / .glb). Les tuiles et décors KayKit
    /// ne contiennent qu'un maillage, sans transformation : on peut le réutiliser tel quel.
    /// </summary>
    private static Mesh? LoadMesh(string path)
    {
        var scene = GD.Load<PackedScene>(path);
        if (scene is null)
        {
            return null;
        }

        Node root = scene.Instantiate();
        Mesh? mesh = FindMesh(root);
        root.Free();
        return mesh;
    }

    private static Mesh? FindMesh(Node node)
    {
        if (node is MeshInstance3D { Mesh: { } mesh })
        {
            return mesh;
        }

        foreach (Node child in node.GetChildren())
        {
            if (FindMesh(child) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>Surbrillance de case aux couleurs de la charte (bleu d'éveil, lumineux).</summary>
    private MeshInstance3D CreateHighlight()
    {
        var mesh = new CylinderMesh
        {
            TopRadius = _layout.CircumRadius * 0.96f,
            BottomRadius = _layout.CircumRadius * 0.96f,
            Height = 0.04f,
            RadialSegments = 6,
            Rings = 1,
            Material = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.247f, 0.663f, 1f, 0.35f),
                EmissionEnabled = true,
                Emission = new Color(0.247f, 0.663f, 1f),
                EmissionEnergyMultiplier = 1.5f,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            },
        };

        return new MeshInstance3D { Name = "Highlight", Mesh = mesh };
    }

    /// <summary>Hachage entier stable d'une case (aucun aléatoire : même grille à chaque lancement).</summary>
    private static uint Hash(HexCoord hex)
    {
        unchecked
        {
            uint h = (uint)(hex.Q * 73856093) ^ (uint)(hex.R * 19349663);
            h ^= h >> 13;
            h *= 0x5bd1e995;
            h ^= h >> 15;
            return h;
        }
    }
}
