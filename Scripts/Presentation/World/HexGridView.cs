using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Simulation.Hex;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>
/// Affiche une <see cref="HexMap"/> avec les modèles KayKit (sol et décor), et des calques
/// colorés par case : zone de combat, cases atteignables, chemin, cibles, case survolée.
/// </summary>
/// <remarks>
/// <para>
/// Rendu : un <see cref="MultiMeshInstance3D"/> par modèle (herbe, eau, chaque arbre…). Une
/// seule commande de dessin par modèle, quel que soit le nombre de tuiles : c'est la base de la
/// technique prévue pour les chunks (notes de conception §5).
/// </para>
/// <para>
/// Les tuiles (générées sur la plateforme IA avec Blender, voir CREDITS.md) respectent la norme du projet (2 m d'un côté plat à l'autre,
/// « pointe en haut » selon Z, dessus à Y = 0) : elles se posent directement aux positions
/// données par <see cref="HexLayout"/>.
/// </para>
/// <para>
/// Ce nœud ne décide de rien : il affiche la carte que lui donne la simulation. Le choix du
/// modèle exact (quel arbre, quelle rotation) dépend seulement d'un hachage de la case, pour
/// varier le décor sans aléatoire.
/// </para>
/// </remarks>
public partial class HexGridView : Node3D
{
    private const string HexPack = "res://Assets/Models/KayKit_MedievalHexagon/";
    private const string Generated = "res://Assets/Models/Generated/tiles/";
    private const string WaterTile = Generated + "hex_water.glb";

    // Tuiles générées par Tools/blender/generer_decor.py aux cotes exactes de la norme. L'herbe simple
    // revient plus souvent : les variantes (fleurs, terre battue) restent des touches.
    private static readonly string[] GrassTiles =
    {
        Generated + "hex_grass_a.glb",
        Generated + "hex_grass_a.glb",
        Generated + "hex_grass_a.glb",
        Generated + "hex_grass_a.glb",
        Generated + "hex_grass_a.glb",
        Generated + "hex_grass_a.glb",
        Generated + "hex_grass_flowers.glb",
        Generated + "hex_grass_trodden.glb",
    };

    private const string Nature = HexPack + "decoration/nature/";

    // Arbres et rochers low poly générés par Tools/blender/generer_decor.py (même palette que les tuiles).
    private const string Flora = "res://Assets/Models/Generated/nature/";

    // Variantes de modèle par type de décor, avec leur échelle (les petits rochers sont agrandis
    // pour qu'on comprenne qu'ils bloquent le passage).
    private static readonly Dictionary<HexFeature, (string Path, float Scale)[]> FeatureModels = new()
    {
        [HexFeature.Trees] = new[]
        {
            (Flora + "grove_a.glb", 1f),
            (Flora + "grove_b.glb", 1f),
            (Flora + "grove_c.glb", 1f),
        },
        [HexFeature.Rock] = new[]
        {
            (Flora + "rock_a.glb", 3f),
            (Flora + "rock_b.glb", 3f),
            (Flora + "rock_c.glb", 3f),
            (Flora + "rock_d.glb", 3f),
        },
        [HexFeature.Hill] = new[]
        {
            (Nature + "hills_A_trees.gltf", 1f),
            (Nature + "hills_B_trees.gltf", 1f),
        },
    };

    private HexLayout _layout = HexLayout.Standard;
    private HexMap _map = new();
    private MeshInstance3D _highlight = null!;
    private MultiMeshInstance3D _zoneOverlay = null!;
    private MultiMeshInstance3D _hintOverlay = null!;
    private ShaderMaterial _fogMaterial = null!;
    private Image _fogImage = null!;
    private ImageTexture _fogTexture = null!;
    private HexCoord _fogOrigin;
    private int _fogSize;
    private readonly Dictionary<string, Node3D> _chunks = new();
    private readonly List<(Node3D Prop, HexCoord Cell)> _props = new();

    /// <summary>
    /// Taille des cases par rapport à la norme de 2 m. 1 = petites cases (combat) ; 5 = grandes
    /// dalles de 10 m pour l'exploration, garnies de plusieurs arbres ou rochers chacune. À
    /// régler avant l'entrée du nœud dans l'arbre.
    /// </summary>
    [Export(PropertyHint.Range, "1,10,0.5")]
    public float TileScale { get; set; } = 1f;

    /// <summary>Disposition utilisée pour convertir cases et positions.</summary>
    public HexLayout Layout => _layout;

    /// <summary>Carte affichée.</summary>
    public HexMap Map => _map;

    /// <summary>Hauteur du dessus des tuiles (Y), utile pour viser une case à la souris.</summary>
    public float TopY => 0f;

    /// <summary>Élévation d'un niveau de hauteur (les tuiles font 1 m d'épaisseur : pas de trou jusqu'à 2 niveaux).</summary>
    public const float HeightStep = 0.45f;

    public override void _Ready()
    {
        _layout = new HexLayout(HexLayout.StandardTileWidth * TileScale);
        _highlight = new MeshInstance3D { Name = "Highlight", Mesh = CreateFlatHex(0.96f, new Color(0.498f, 0.816f, 1f, 0.45f)) };
        AddChild(_highlight);
        _highlight.Visible = false;

        _zoneOverlay = CreateOverlay("ZoneOverlay");
        _hintOverlay = CreateOverlay("HintOverlay");
    }

    /// <summary>Construit l'affichage de toute la carte (carte fixe : combat). À appeler une fois.</summary>
    public void Build(HexMap map)
    {
        _map = map;
        int extent = map.Coords.Select(c => System.Math.Max(System.Math.Abs(c.Q), System.Math.Abs(c.R))).DefaultIfEmpty(0).Max();
        CreateFogMaterial(new HexCoord(-extent, -extent), extent * 2 + 1);
        BuildCells(this, map.Cells);
    }

    /// <summary>
    /// Prépare l'affichage d'une carte qui se charge par chunks (monde, §5). La carte grandit et
    /// rétrécit ; chaque chunk est un nœud à part (<see cref="AddChunk"/>, <see cref="RemoveChunk"/>).
    /// </summary>
    /// <param name="map">Carte des dalles chargées (partagée avec la simulation).</param>
    /// <param name="fogWindow">Côté (en dalles) de la fenêtre du brouillard : tout le bloc chargé.</param>
    public void BuildStreaming(HexMap map, int fogWindow)
    {
        _map = map;
        CreateFogMaterial(HexCoord.Zero, fogWindow);
    }

    /// <summary>Affiche un chunk (ses dalles doivent déjà être dans la carte).</summary>
    public void AddChunk(string key, IEnumerable<HexCoord> cells)
    {
        RemoveChunk(key);
        var node = new Node3D { Name = key };
        AddChild(node);
        _chunks[key] = node;
        BuildCells(node, cells.Where(_map.Contains).Select(c => new KeyValuePair<HexCoord, HexCell>(c, _map[c])));
    }

    /// <summary>Retire l'affichage d'un chunk.</summary>
    public void RemoveChunk(string key)
    {
        if (_chunks.Remove(key, out Node3D? node))
        {
            RemoveChild(node);
            node.QueueFree();
        }
    }

    /// <summary>
    /// Recentre la fenêtre du brouillard : sa texture ne couvre que le bloc de chunks chargé.
    /// </summary>
    /// <param name="origin">Coin (q et r minimaux) de la fenêtre.</param>
    public void MoveFogWindow(HexCoord origin)
    {
        _fogOrigin = origin;
        _fogMaterial.SetShaderParameter("map_offset", new Vector2(-origin.Q, -origin.R));
        // Les décors uniques (ruines, bâtiments) d'un chunk déchargé disparaissent avec lui.
        foreach ((Node3D prop, HexCoord cell) in _props)
        {
            prop.Visible = _map.Contains(cell);
        }
    }

    private void BuildCells(Node3D parent, IEnumerable<KeyValuePair<HexCoord, HexCell>> cells)
    {

        // Regroupe les positions par modèle, puis crée un MultiMesh par modèle.
        var placements = new Dictionary<string, List<Transform3D>>();

        void Place(string path, Vector3 position, float yawDegrees, Vector3 scale)
        {
            if (!placements.TryGetValue(path, out List<Transform3D>? list))
            {
                list = new List<Transform3D>();
                placements[path] = list;
            }

            Basis basis = new Basis(Vector3.Up, Mathf.DegToRad(yawDegrees)).Scaled(scale);
            list.Add(new Transform3D(basis, position));
        }

        // Sol des grandes dalles : agrandi à plat (l'épaisseur de la tuile ne change pas).
        var groundScale = new Vector3(TileScale, 1f, TileScale);
        foreach ((HexCoord cell, HexCell content) in cells)
        {
            uint hash = Hash(cell);
            int rotation = (int)((hash >> 8) % 6);
            Vector3 center = CellToLocal(cell);

            if (content.Terrain == HexTerrain.Water)
            {
                Place(WaterTile, center, 0f, groundScale);
                continue;
            }

            // Rotation par pas de 60° : le motif hexagonal reste aligné, mais le décor varie.
            Place(GrassTiles[(hash >> 16) % (uint)GrassTiles.Length], center, 60f * rotation, groundScale);

            if (TileScale <= 1f)
            {
                if (FeatureModels.TryGetValue(content.Feature, out (string Path, float Scale)[]? variants))
                {
                    (string path, float scale) = variants[(int)(hash % (uint)variants.Length)];
                    Place(path, center, 60f * rotation, Vector3.One * scale);
                }

                continue;
            }

            foreach ((string path, Vector3 offset, float yaw, Vector3 scale) in LargeTileDecor(content.Feature, hash))
            {
                Place(path, center + offset, yaw, scale);
            }
        }

        foreach ((string path, List<Transform3D> transforms) in placements)
        {
            if (LoadMesh(path) is not { } mesh)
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

            // Le brouillard se dessine par-dessus chaque tuile et chaque décor (MaterialOverlay).
            parent.AddChild(new MultiMeshInstance3D { Name = path.GetFile().GetBaseName(), Multimesh = multiMesh, MaterialOverlay = _fogMaterial });
        }
    }

    /// <summary>
    /// Pose un décor isolé (ruine…) sur une case, voilé par le brouillard comme le reste. À la
    /// différence des arbres (regroupés en MultiMesh), c'est un nœud à part : à réserver aux
    /// quelques décors uniques.
    /// </summary>
    /// <param name="scene">Modèle à poser.</param>
    /// <param name="cell">Case d'accueil.</param>
    /// <param name="offset">Décalage depuis le centre de la case (unités locales).</param>
    /// <param name="yawDegrees">Rotation autour de l'axe vertical.</param>
    /// <param name="scale">Échelle uniforme.</param>
    public void AddProp(PackedScene scene, HexCoord cell, Vector3 offset, float yawDegrees, float scale)
    {
        if (scene.Instantiate() is not Node3D prop)
        {
            return;
        }

        prop.Position = CellToLocal(cell) + offset;
        prop.RotationDegrees = new Vector3(0f, yawDegrees, 0f);
        prop.Scale = Vector3.One * scale;
        AddChild(prop);
        _props.Add((prop, cell));
        ApplyFogOverlay(prop);
    }

    private void ApplyFogOverlay(Node node)
    {
        if (node is GeometryInstance3D geometry)
        {
            geometry.MaterialOverlay = _fogMaterial;
        }

        foreach (Node child in node.GetChildren())
        {
            ApplyFogOverlay(child);
        }
    }

    /// <summary>Vrai si la case fait partie de la carte affichée.</summary>
    public bool Contains(HexCoord hex) => _map.Contains(hex);

    /// <summary>Position 3D (globale) du centre du dessus de la case.</summary>
    public Vector3 CellToWorld(HexCoord hex) => ToGlobal(CellToLocal(hex));

    /// <summary>
    /// Case sous le pointeur de la souris, ou <c>null</c>. On projette un rayon depuis la caméra
    /// et on prend son intersection avec le plan du dessus des tuiles : exact et sans physique.
    /// </summary>
    public HexCoord? PickCell(Camera3D camera, Vector2 screenPosition)
    {
        Vector3 origin = camera.ProjectRayOrigin(screenPosition);
        Vector3 direction = camera.ProjectRayNormal(screenPosition);
        var topPlane = new Plane(Vector3.Up, GlobalPosition.Y + TopY);
        if (topPlane.IntersectsRay(origin, direction) is not { } hit)
        {
            return null;
        }

        // Passage des coordonnées Godot (X, Z) au plan 2D de la simulation (X, Y).
        Vector3 local = ToLocal(hit);
        HexCoord cell = _layout.WorldToHex(new System.Numerics.Vector2(local.X, local.Z));
        return Contains(cell) ? cell : null;
    }

    /// <summary>Case qui contient le point du monde donné (même hors de la carte).</summary>
    public HexCoord WorldToCell(Vector3 world)
    {
        Vector3 local = ToLocal(world);
        return _layout.WorldToHex(new System.Numerics.Vector2(local.X, local.Z));
    }

    /// <summary>Met en surbrillance la case survolée, ou retire la surbrillance si <c>null</c>.</summary>
    public void SetHighlight(HexCoord? hex)
    {
        if (hex is not { } cell || !Contains(cell))
        {
            _highlight.Visible = false;
            return;
        }

        _highlight.Position = CellToLocal(cell) + new Vector3(0f, 0.06f, 0f);
        _highlight.Visible = true;
    }

    /// <summary>Calque de fond : zone de combat (cases de fuite, extérieur assombri).</summary>
    public void SetZoneOverlay(IReadOnlyCollection<(HexCoord Cell, Color Color)> cells) => FillOverlay(_zoneOverlay, cells, 0.03f);

    /// <summary>Calque d'aide : cases atteignables, chemin, cibles.</summary>
    public void SetHintOverlay(IReadOnlyCollection<(HexCoord Cell, Color Color)> cells) => FillOverlay(_hintOverlay, cells, 0.045f);

    /// <summary>
    /// Copie l'état du brouillard dans la texture lue par le shader (un pixel par case). Tant
    /// que cette méthode n'est pas appelée, toute la carte est visible.
    /// </summary>
    public void SetFog(FogOfWar fog)
    {
        foreach (HexCoord cell in _map.Coords)
        {
            float value = fog.StateOf(cell) switch
            {
                CellVisibility.Visible => 1f,
                CellVisibility.Explored => 0.5f,
                _ => 0f,
            };
            int x = cell.Q - _fogOrigin.Q;
            int y = cell.R - _fogOrigin.R;
            if (x >= 0 && y >= 0 && x < _fogSize && y < _fogSize)
            {
                _fogImage.SetPixel(x, y, new Color(value, 0f, 0f));
            }
        }

        _fogTexture.Update(_fogImage);
    }

    /// <summary>
    /// Prépare la texture du brouillard (carrée, couvrant les coordonnées axiales de la carte) et
    /// le matériau qui la lit. Au départ, tout est visible.
    /// </summary>
    private void CreateFogMaterial(HexCoord origin, int size)
    {
        _fogOrigin = origin;
        _fogSize = size;
        _fogImage = Image.CreateEmpty(size, size, false, Image.Format.R8);
        _fogImage.Fill(Colors.Red);
        _fogTexture = ImageTexture.CreateFromImage(_fogImage);

        _fogMaterial = new ShaderMaterial { Shader = GD.Load<Shader>("res://Assets/Shaders/fog_of_war.gdshader") };
        _fogMaterial.SetShaderParameter("fog_map", _fogTexture);
        _fogMaterial.SetShaderParameter("world_to_grid", new Projection(GlobalTransform.AffineInverse()));
        _fogMaterial.SetShaderParameter("hex_radius", _layout.CircumRadius);
        _fogMaterial.SetShaderParameter("map_offset", new Vector2(-origin.Q, -origin.R));
        _fogMaterial.SetShaderParameter("map_size", (float)size);
    }

    /// <summary>
    /// Décor d'une grande dalle : une forêt est faite de nombreux arbres, une zone rocheuse de
    /// plusieurs rochers, une colline d'un relief agrandi ; une prairie a parfois un arbre isolé.
    /// Tirage déterminé par le hachage de la case : même rendu à chaque lancement.
    /// </summary>
    private IEnumerable<(string Path, Vector3 Offset, float Yaw, Vector3 Scale)> LargeTileDecor(HexFeature feature, uint hash)
    {
        uint state = hash | 1u;
        float Next()
        {
            // Petit générateur xorshift : assez bon pour disperser du décor.
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return (state & 0xFFFFFF) / (float)0x1000000;
        }

        float spread = _layout.CircumRadius * 0.78f;
        Vector3 Spot()
        {
            // Tirage uniforme dans un disque (racine carrée pour ne pas tasser au centre).
            float angle = Next() * Mathf.Tau;
            float distance = Mathf.Sqrt(Next()) * spread;
            return new Vector3(Mathf.Cos(angle) * distance, 0f, Mathf.Sin(angle) * distance);
        }

        string[] trees = { Flora + "grove_a.glb", Flora + "grove_b.glb", Flora + "grove_c.glb", Flora + "pine_a.glb", Flora + "pine_b.glb", Flora + "broadleaf_a.glb", Flora + "broadleaf_b.glb" };
        string[] rocks = { Flora + "rock_a.glb", Flora + "rock_b.glb", Flora + "rock_c.glb", Flora + "rock_d.glb" };
        string Pick(string[] options) => options[(int)(Next() * options.Length) % options.Length];

        switch (feature)
        {
            case HexFeature.Trees:
                int count = 9 + (int)(Next() * 4);
                for (int i = 0; i < count; i++)
                {
                    yield return (Pick(trees), Spot(), Next() * 360f, Vector3.One * (1.3f + Next() * 0.7f));
                }

                break;
            case HexFeature.Rock:
                for (int i = 0; i < 5; i++)
                {
                    yield return (Pick(rocks), Spot(), Next() * 360f, Vector3.One * (2.5f + Next() * 2f));
                }

                yield return (Pick(trees), Spot(), Next() * 360f, Vector3.One * 1.4f);
                break;
            case HexFeature.Hill:
                string hill = Next() < 0.5f ? Nature + "hills_A_trees.gltf" : Nature + "hills_B_trees.gltf";
                yield return (hill, Vector3.Zero, 60f * (int)(Next() * 6), new Vector3(TileScale * 0.95f, TileScale * 0.55f, TileScale * 0.95f));
                break;
            default:
                if (Next() < 0.35f)
                {
                    yield return (Pick(trees), Spot(), Next() * 360f, Vector3.One * 1.5f);
                }

                if (Next() < 0.25f)
                {
                    yield return (Pick(rocks), Spot(), Next() * 360f, Vector3.One * 2f);
                }

                break;
        }
    }

    private Vector3 CellToLocal(HexCoord hex)
    {
        System.Numerics.Vector2 center = _layout.HexToWorld(hex);
        // Buttes du combat (§7.5) : chaque niveau de hauteur surélève la tuile, et ce qui s'y tient.
        float height = _map.TryGet(hex, out HexCell cell) ? cell.Height * HeightStep : 0f;
        return new Vector3(center.X, TopY + height, center.Y);
    }

    private void FillOverlay(MultiMeshInstance3D overlay, IReadOnlyCollection<(HexCoord Cell, Color Color)> cells, float height)
    {
        MultiMesh multiMesh = overlay.Multimesh;
        multiMesh.InstanceCount = cells.Count;
        int i = 0;
        foreach ((HexCoord cell, Color color) in cells)
        {
            multiMesh.SetInstanceTransform(i, new Transform3D(Basis.Identity, CellToLocal(cell) + new Vector3(0f, height, 0f)));
            multiMesh.SetInstanceColor(i, color);
            i++;
        }
    }

    private MultiMeshInstance3D CreateOverlay(string name)
    {
        var overlay = new MultiMeshInstance3D
        {
            Name = name,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Multimesh = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseColors = true,
                // Blanc : la couleur réelle vient de chaque instance.
                Mesh = CreateFlatHex(0.94f, Colors.White),
            },
        };
        AddChild(overlay);
        return overlay;
    }

    /// <summary>Hexagone plat, translucide et non éclairé, pour les calques.</summary>
    private CylinderMesh CreateFlatHex(float sizeRatio, Color color) => new()
    {
        TopRadius = _layout.CircumRadius * sizeRatio,
        BottomRadius = _layout.CircumRadius * sizeRatio,
        Height = 0.02f,
        RadialSegments = 6,
        Rings = 1,
        Material = new StandardMaterial3D
        {
            AlbedoColor = color,
            VertexColorUseAsAlbedo = true,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        },
    };

    /// <summary>
    /// Récupère le maillage d'un modèle importé (.gltf / .glb). Les tuiles et décors KayKit
    /// ne contiennent qu'un maillage, sans transformation : on peut le réutiliser tel quel.
    /// </summary>
    private static Mesh? LoadMesh(string path)
    {
        if (GD.Load<PackedScene>(path)?.Instantiate() is not { } root)
        {
            return null;
        }

        Mesh? mesh = (root as MeshInstance3D)?.Mesh;
        if (mesh is null && root.FindChildren("*", nameof(MeshInstance3D), true, false) is { Count: > 0 } found)
        {
            mesh = ((MeshInstance3D)found[0]).Mesh;
        }

        root.Free();
        return mesh;
    }

    /// <summary>Hachage entier stable d'une case (aucun aléatoire : même rendu à chaque lancement).</summary>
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
