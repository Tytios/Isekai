using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Simulation.Hex;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>
/// Affiche une <see cref="HexMap"/> avec les modèles générés (sol et décor), et des calques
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

    private static readonly string[] CaveTiles = { Generated + "hex_cave_a.glb", Generated + "hex_cave_a.glb", Generated + "hex_cave_b.glb" };

    // Arbres et rochers low poly générés par Tools/blender/generer_decor.py (même palette que les tuiles).
    private static readonly string[] PavedTiles = { Generated + "hex_paved_a.glb", Generated + "hex_paved_b.glb" };
    private static readonly string[] DirtTiles = { Generated + "hex_dirt_a.glb", Generated + "hex_dirt_b.glb" };

    /// <summary>Sous terre, les rochers sont des concrétions.</summary>
    private static readonly (string Path, float Scale)[] CaveRocks = { ("res://Assets/Models/Generated/arena/stalagmite_a.glb", 1f), ("res://Assets/Models/Generated/arena/stalagmite_b.glb", 1f) };

    private const string Flora = "res://Assets/Models/Generated/nature/";

    // Variantes de modèle par type de décor, avec leur échelle (les petits rochers sont agrandis
    // pour qu'on comprenne qu'ils bloquent le passage).
    /// <summary>Rochers et arbres d'un terrain de combat : on peut les renverser.</summary>
    private readonly Dictionary<HexCoord, (MultiMesh Mesh, int Index)> _standing = new();
    private static readonly Dictionary<HexFeature, (string Path, float Scale)[]> FeatureModels = new()
    {
        [HexFeature.Trees] = new[]
        {
            // Jeunes arbres à peine plus hauts qu'un héros : un géant cacherait les combattants derrière lui.
            (Flora + "sapling_pine_a.glb", 1f),
            (Flora + "sapling_pine_b.glb", 1f),
            (Flora + "sapling_broad.glb", 1f),
        },
        [HexFeature.Stump] = new[]
        {
            (Flora + "stump_a.glb", 1f),
            (Flora + "stump_b.glb", 1f),
            (Flora + "fallen_log.glb", 1f),
        },
        [HexFeature.Rock] = new[]
        {
            (Flora + "rock_a.glb", 5f),
            (Flora + "rock_b.glb", 5f),
            (Flora + "rock_c.glb", 5f),
            (Flora + "rock_d.glb", 5f),
        },
        [HexFeature.Wall] = new[]
        {
            ("res://Assets/Models/Generated/arena/wall_a.glb", 1f),
            ("res://Assets/Models/Generated/arena/wall_b.glb", 1f),
            ("res://Assets/Models/Generated/arena/wall_c.glb", 1f),
        },
        [HexFeature.Crate] = new[]
        {
            ("res://Assets/Models/Generated/arena/crates.glb", 1f),
        },
        [HexFeature.Brazier] = new[]
        {
            ("res://Assets/Models/Generated/den/den_brazier.glb", 1f),
        },
        [HexFeature.Hill] = new[]
        {
            (Flora + "hill_a.glb", 1f),
            (Flora + "hill_b.glb", 1f),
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
    private float[] _fogShown = System.Array.Empty<float>();
    private float[] _fogTarget = System.Array.Empty<float>();
    private byte[] _fogBytes = System.Array.Empty<byte>();
    private bool _fogMoving;
    private Color _mistColor = new(0.05f, 0.07f, 0.11f);
    private readonly List<ShaderMaterial> _fogReaders = new();
    private readonly Dictionary<string, List<HexCoord>> _chunkCells = new();
    private readonly Dictionary<string, Node3D> _chunks = new();
    private readonly List<(Node3D Prop, HexCoord Cell)> _props = new();

    /// <summary>
    /// Taille des cases par rapport à la norme de 2 m. 1 = petites cases (combat) ; 5 = grandes
    /// dalles de 10 m pour l'exploration, garnies de plusieurs arbres ou rochers chacune. À
    /// régler avant l'entrée du nœud dans l'arbre.
    /// </summary>
    [Export(PropertyHint.Range, "1,10,0.5")]
    public float TileScale { get; set; } = 1f;

    /// <summary>Combat sous terre : sol de pierre. À régler avant <see cref="Build"/>.</summary>
    public bool Cave { get; set; }

    /// <summary>Les chemins sont dallés (ruines, salles bâties) plutôt que de terre battue. À régler avant <see cref="Build"/>.</summary>
    public bool Paved { get; set; }

    /// <summary>Disposition utilisée pour convertir cases et positions.</summary>
    public HexLayout Layout => _layout;

    /// <summary>Carte affichée.</summary>
    public HexMap Map => _map;

    /// <summary>Paysage continu (monde) ; absent d'une carte de combat, qui montre ses tuiles.</summary>
    public WorldTerrain? Terrain { get; private set; }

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
    /// <param name="relief">Relief du paysage.</param>
    /// <param name="keepClear">Dalles sans arbre ni rocher (village, camp).</param>
    /// <param name="floor">Plancher du centre de formation, sans herbe.</param>
    /// <param name="slabs">Sols de pierre ronds, sans herbe.</param>
    /// <param name="solids">Ce qui est posé dans le monde : ni arbre ni rocher au travers.</param>
    public void BuildStreaming(HexMap map, int fogWindow, TerrainRelief relief, System.Func<HexCoord, bool> keepClear, Rect2 floor, IReadOnlyList<(System.Numerics.Vector2 Center, float Radius)> slabs, System.Func<IEnumerable<(System.Numerics.Vector2 Center, float Radius)>> solids)
    {
        _map = map;
        CreateFogMaterial(HexCoord.Zero, fogWindow);
        Terrain = new WorldTerrain(this, relief, keepClear, floor, slabs, solids);
    }

    /// <summary>Hauteur du sol (monde) sous un point.</summary>
    public float GroundHeight(Vector3 world)
    {
        Vector3 local = ToLocal(world);
        return GlobalPosition.Y + (Terrain?.HeightAt(new System.Numerics.Vector2(local.X, local.Z)) ?? TopY);
    }

    /// <summary>Le même point, posé sur le sol.</summary>
    public Vector3 OnGround(Vector3 world) => new(world.X, GroundHeight(world), world.Z);

    /// <summary>
    /// Le meilleur endroit, près de ce point, où poser un objet : au sec, à plat, sans bord qui flotte
    /// (<see cref="TerrainRelief.FindFooting"/>). Tout ce qu'on dépose dans le monde passe par ici.
    /// </summary>
    /// <param name="world">Où l'on voudrait le poser.</param>
    /// <param name="footprint">Rayon de l'objet au sol, en mètres.</param>
    /// <param name="reach">Jusqu'où on peut le décaler.</param>
    public Vector3 SetDown(Vector3 world, float footprint, float reach)
    {
        if (Terrain is null)
        {
            return OnGround(world);
        }

        Footing spot = FootingAt(world, footprint, reach);
        return ToGlobal(new Vector3(spot.Point.X, spot.Height, spot.Point.Y));
    }

    public Footing FootingAt(Vector3 world, float footprint, float reach)
    {
        Vector3 local = ToLocal(world);
        var at = new System.Numerics.Vector2(local.X, local.Z);
        return Terrain?.Relief.FindFooting(at, footprint, reach) ?? new Footing(at, TopY, 0f, true);
    }

    /// <summary>Point du sol sous la souris, relief compris (<c>null</c> si on vise le ciel).</summary>
    public Vector3? PickGround(Camera3D camera, Vector2 screenPosition)
    {
        Vector3 origin = camera.ProjectRayOrigin(screenPosition);
        Vector3 direction = camera.ProjectRayNormal(screenPosition);
        float height = GlobalPosition.Y;
        Vector3? hit = null;
        // On vise un plan horizontal, puis on le recale à la hauteur du sol trouvé : quelques
        // passes suffisent, le relief étant doux.
        for (int i = 0; i < 5; i++)
        {
            hit = new Plane(Vector3.Up, height).IntersectsRay(origin, direction);
            if (hit is not { } point)
            {
                return null;
            }

            height = GroundHeight(point);
        }

        return hit is { } last ? OnGround(last) : null;
    }

    /// <summary>Affiche un chunk (ses dalles doivent déjà être dans la carte).</summary>
    /// <param name="key">Nom du chunk.</param>
    /// <param name="cells">Ses dalles.</param>
    /// <param name="draft">Paysage déjà calculé (sinon, il l'est ici).</param>
    public void AddChunk(string key, IEnumerable<HexCoord> cells, WorldTerrain.Draft? draft = null)
    {
        RemoveChunk(key);
        var node = new Node3D { Name = key };
        AddChild(node);
        _chunks[key] = node;
        List<HexCoord> loaded = cells.Where(_map.Contains).ToList();
        if (Terrain is not null)
        {
            _chunkCells[key] = loaded;
            Terrain.Build(node, draft ?? Terrain.Plan(loaded)());
            return;
        }

        BuildCells(node, loaded.Select(c => new KeyValuePair<HexCoord, HexCell>(c, _map[c])));
    }

    /// <summary>Retire l'affichage d'un chunk.</summary>
    public void RemoveChunk(string key)
    {
        if (_chunks.Remove(key, out Node3D? node))
        {
            Terrain?.Uproot(node);
            RemoveChild(node);
            node.QueueFree();
            if (_chunkCells.Remove(key, out List<HexCoord>? cells))
            {
                Terrain?.Forget(cells);
            }
        }
    }

    /// <summary>
    /// Recentre la fenêtre du brouillard : sa texture ne couvre que le bloc de chunks chargé.
    /// </summary>
    /// <param name="origin">Coin (q et r minimaux) de la fenêtre.</param>
    public void MoveFogWindow(HexCoord origin)
    {
        // Le brouillard déjà affiché glisse avec la fenêtre : pas de saut quand un chunk se charge.
        var shown = new float[_fogShown.Length];
        for (int y = 0; y < _fogSize; y++)
        {
            for (int x = 0; x < _fogSize; x++)
            {
                int oldX = x + origin.Q - _fogOrigin.Q;
                int oldY = y + origin.R - _fogOrigin.R;
                bool kept = oldX >= 0 && oldY >= 0 && oldX < _fogSize && oldY < _fogSize;
                shown[y * _fogSize + x] = kept ? _fogShown[oldY * _fogSize + oldX] : 0f;
            }
        }

        _fogShown = shown;
        System.Array.Clear(_fogTarget);
        _fogOrigin = origin;
        foreach (ShaderMaterial material in _fogReaders)
        {
            material.SetShaderParameter("map_offset", new Vector2(-origin.Q, -origin.R));
        }

        UploadFog();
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

        var standing = new List<(HexCoord Cell, string Path, int Index)>();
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

        foreach ((HexCoord cell, HexCell content) in cells)
        {
            uint hash = Hash(cell);
            int rotation = (int)((hash >> 8) % 6);
            Vector3 center = CellToLocal(cell);

            if (content.Terrain == HexTerrain.Water)
            {
                Place(WaterTile, center, 0f, Vector3.One);
                continue;
            }

            // Rotation par pas de 60° : le motif hexagonal reste aligné, mais le décor varie.
            string[] ground = content.Terrain == HexTerrain.Path ? (Paved ? PavedTiles : DirtTiles) : Cave ? CaveTiles : GrassTiles;
            Place(ground[(hash >> 16) % (uint)ground.Length], center, 60f * rotation, Vector3.One);

            if (FeatureModels.TryGetValue(content.Feature, out (string Path, float Scale)[]? variants))
            {
                variants = Cave && content.Feature == HexFeature.Rock ? CaveRocks : variants;
                (string path, float scale) = variants[(int)(hash % (uint)variants.Length)];
                Place(path, center, 60f * rotation, Vector3.One * scale);
                if (content.Feature is HexFeature.Rock or HexFeature.Trees)
                {
                    standing.Add((cell, path, placements[path].Count - 1));
                }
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

            foreach ((HexCoord cell, _, int index) in standing.Where(r => r.Path == path))
            {
                _standing[cell] = (multiMesh, index);
            }

            if (GrassTiles.Contains(path))
            {
                Tint(mesh);
            }

            // Le brouillard se dessine par-dessus chaque tuile et chaque décor (MaterialOverlay).
            parent.AddChild(new MultiMeshInstance3D { Name = path.GetFile().GetBaseName(), Multimesh = multiMesh, MaterialOverlay = _fogMaterial });
        }
    }

    /// <summary>Terrain de combat : couleur du sol où l'on se bat (linéaire) ; aucune, celle des tuiles.</summary>
    public Color? GrassTone { get; set; }

    private static readonly Dictionary<BaseMaterial3D, Color> TileColors = new();

    /// <summary>Les tuiles servent d'un combat à l'autre : leur herbe prend à chaque fois la couleur du lieu.</summary>
    private void Tint(Mesh mesh)
    {
        for (int i = 0; i < mesh.GetSurfaceCount(); i++)
        {
            if (mesh.SurfaceGetMaterial(i) is BaseMaterial3D { ResourceName: "herbe" or "herbe_bord" or "terre" or "chemin" } grass)
            {
                Color own = TileColors.TryGetValue(grass, out Color known) ? known : TileColors[grass] = grass.AlbedoColor;
                // Les plaques de terre se devinent sous l'herbe : franches, elles se liraient comme des chemins ou des pièges.
                Color wanted = (GrassTone ?? default) * (grass.ResourceName == "herbe" ? 1f : 0.55f);
                if (grass.ResourceName is "terre" or "chemin")
                {
                    wanted = (GrassTone ?? default).Lerp(own.SrgbToLinear(), 0.35f) * 0.85f;
                }

                grass.AlbedoColor = GrassTone is null ? own : wanted.LinearToSrgb() with { A = 1f };
            }
        }
    }

    /// <summary>Cette couleur de sol (linéaire) à la saison et au temps qu'il fait, comme « season_apply » dans les shaders.</summary>
    public Color InSeason(Color tone)
    {
        Vector4 tint = SeasonTint;
        Color turned = tone.Lerp(new Color(tint.X, tint.Y, tint.Z) * Mathf.Max(tone.R, Mathf.Max(tone.G, tone.B)), tint.W * 0.8f) * (1f - (0.28f * _wet));
        // Sous la neige, on garde un peu d'herbe : les cases doivent rester lisibles.
        return turned.Lerp(new Color(0.35f, 0.42f, 0.55f), _snow * 0.6f);
    }

    /// <summary>Le rocher de cette case bascule et roule de case en case, puis se brise (ou coule).</summary>
    /// <param name="rock">D'où il part.</param>
    /// <param name="path">Où il passe.</param>
    /// <param name="against">Celui qu'il percute : il va jusqu'à lui avant de s'arrêter.</param>
    /// <param name="sinks">Il finit dans l'eau.</param>
    public async System.Threading.Tasks.Task RollRock(HexCoord rock, IReadOnlyList<HexCoord> path, HexCoord? against, bool sinks)
    {
        if (!_standing.Remove(rock, out (MultiMesh Mesh, int Index) found))
        {
            return;
        }

        Transform3D stood = found.Mesh.GetInstanceTransform(found.Index);
        found.Mesh.SetInstanceTransform(found.Index, new Transform3D(Basis.Identity.Scaled(Vector3.One * 0.0001f), stood.Origin));
        // Il tourne autour de son milieu, pas de son pied.
        float half = found.Mesh.Mesh.GetAabb().Size.Y * stood.Basis.Scale.Y * 0.5f;
        var pivot = new Node3D { Position = stood.Origin + (Vector3.Up * half) };
        pivot.AddChild(new MeshInstance3D { Mesh = found.Mesh.Mesh, Transform = new Transform3D(stood.Basis, Vector3.Down * half) });
        AddChild(pivot);

        List<Vector3> stops = path.Select(CellToLocal).ToList();
        if (against is { } foe)
        {
            stops.Add((stops.Count > 0 ? stops[^1] : stood.Origin).Lerp(CellToLocal(foe), 0.55f));
        }

        Tween tween = CreateTween();
        Vector3 at = stood.Origin;
        foreach (Vector3 stop in stops)
        {
            Vector3 way = (stop - at) with { Y = 0f };
            Vector3 axis = Vector3.Up.Cross(way.Normalized());
            Basis turned = pivot.Basis;
            tween.TweenMethod(Callable.From<float>(angle => pivot.Basis = new Basis(axis, angle) * turned), 0f, way.Length() / Mathf.Max(half, 0.2f) * 0.8f, 0.2);
            tween.Parallel().TweenProperty(pivot, "position", stop + (Vector3.Up * half), 0.2);
            at = stop;
        }

        tween.TweenProperty(pivot, sinks ? "position:y" : "scale", sinks ? at.Y - (half * 2f) : Vector3.One * 0.05f, sinks ? 0.4 : 0.12);
        await ToSignal(tween, Tween.SignalName.Finished);
        pivot.QueueFree();
    }

    /// <summary>Un arbre s'abat de tout son long vers <paramref name="toward"/>, puis s'enfonce dans l'herbe.</summary>
    public async System.Threading.Tasks.Task FellTree(HexCoord tree, HexCoord toward)
    {
        if (!_standing.Remove(tree, out (MultiMesh Mesh, int Index) found))
        {
            return;
        }

        Transform3D stood = found.Mesh.GetInstanceTransform(found.Index);
        found.Mesh.SetInstanceTransform(found.Index, new Transform3D(Basis.Identity.Scaled(Vector3.One * 0.0001f), stood.Origin));
        var trunk = new Node3D { Position = stood.Origin };
        trunk.AddChild(new MeshInstance3D { Mesh = found.Mesh.Mesh, Transform = new Transform3D(stood.Basis, Vector3.Zero) });
        AddChild(trunk);

        Vector3 way = (CellToLocal(toward) - stood.Origin) with { Y = 0f };
        Vector3 axis = Vector3.Up.Cross(way.Normalized());
        Tween tween = CreateTween();
        // Il hésite, puis tombe de plus en plus vite.
        tween.TweenMethod(Callable.From<float>(angle => trunk.Basis = new Basis(axis, angle)), 0f, 0.12f, 0.25).SetTrans(Tween.TransitionType.Sine);
        tween.TweenMethod(Callable.From<float>(angle => trunk.Basis = new Basis(axis, angle)), 0.12f, 1.5f, 0.42).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
        await ToSignal(tween, Tween.SignalName.Finished);
        Tween gone = CreateTween();
        gone.TweenInterval(0.9);
        gone.TweenProperty(trunk, "position:y", stood.Origin.Y - 1.2f, 0.7);
        gone.TweenCallback(Callable.From(trunk.QueueFree));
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
    /// <param name="footprint">Rayon au sol, en mètres.</param>
    /// <param name="reach">Jusqu'où le décaler pour trouver du plat.</param>
    public Node3D? AddProp(PackedScene scene, HexCoord cell, Vector3 offset, float yawDegrees, float scale, float footprint = 1f, float reach = 1.5f)
    {
        if (scene.Instantiate() is not Node3D prop)
        {
            return null;
        }

        prop.Position = CellToLocal(cell) + offset;
        if (Terrain is not null)
        {
            // Posé à plat et au sec, un peu enfoncé pour que les fondations ne flottent pas.
            Footing spot = Terrain.Relief.FindFooting(new System.Numerics.Vector2(prop.Position.X, prop.Position.Z), footprint, reach);
            prop.Position = new Vector3(spot.Point.X, spot.Height - 0.08f, spot.Point.Y);
        }

        prop.RotationDegrees = new Vector3(0f, yawDegrees, 0f);
        prop.Scale = Vector3.One * scale;
        AddChild(prop);
        _props.Add((prop, cell));
        ApplyFogOverlay(prop);
        return prop;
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
    /// Copie l'état du brouillard dans la texture lue par les shaders (un pixel par case). Tant
    /// que cette méthode n'est pas appelée, toute la carte est visible. Dans le monde, le
    /// brouillard se lève et retombe en douceur (voir <see cref="_Process"/>).
    /// </summary>
    /// <param name="fog">État du brouillard.</param>
    /// <param name="immediate">Sans transition (chargement, retour de combat).</param>
    public void SetFog(FogOfWar fog, bool immediate = false)
    {
        foreach (HexCoord cell in _map.Coords)
        {
            int x = cell.Q - _fogOrigin.Q;
            int y = cell.R - _fogOrigin.R;
            if (x >= 0 && y >= 0 && x < _fogSize && y < _fogSize)
            {
                _fogTarget[y * _fogSize + x] = fog.StateOf(cell) switch
                {
                    CellVisibility.Visible => 1f,
                    CellVisibility.Explored => 0.5f,
                    _ => 0f,
                };
            }
        }

        if (immediate || Terrain is null)
        {
            System.Array.Copy(_fogTarget, _fogShown, _fogShown.Length);
            UploadFog();
        }
        else
        {
            _fogMoving = true;
        }
    }

    public override void _Process(double delta)
    {
        if (!_fogMoving)
        {
            return;
        }

        _fogMoving = false;
        float step = (float)delta * 1.1f;
        for (int i = 0; i < _fogShown.Length; i++)
        {
            _fogShown[i] = Mathf.MoveToward(_fogShown[i], _fogTarget[i], step);
            _fogMoving |= !Mathf.IsEqualApprox(_fogShown[i], _fogTarget[i]);
        }

        UploadFog();
    }

    /// <summary>Terrain de combat : au-delà de <paramref name="radius"/> cases, sol et décor se fondent dans la nuit.</summary>
    public void DarkenBeyond(int radius, int dressing)
    {
        _fogMaterial.SetShaderParameter("play_radius", (float)radius);
        _fogMaterial.SetShaderParameter("night_depth", Mathf.Max(1f, dressing - 1f));
    }

    private void UploadFog()
    {
        for (int i = 0; i < _fogShown.Length; i++)
        {
            _fogBytes[i] = (byte)Mathf.RoundToInt(_fogShown[i] * 255f);
        }

        _fogImage.SetData(_fogSize, _fogSize, false, Image.Format.R8, _fogBytes);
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
        _fogShown = new float[size * size];
        _fogTarget = new float[size * size];
        _fogBytes = new byte[size * size];
        System.Array.Fill(_fogShown, 1f);
        System.Array.Fill(_fogTarget, 1f);
        _fogImage = Image.CreateEmpty(size, size, false, Image.Format.R8);
        _fogImage.Fill(Colors.Red);
        _fogTexture = ImageTexture.CreateFromImage(_fogImage);

        _fogMaterial = new ShaderMaterial { Shader = GD.Load<Shader>("res://Assets/Shaders/fog_of_war.gdshader") };
        RegisterFog(_fogMaterial);
        _fogMaterial.NextPass = SnowCap;
    }

    /// <summary>Donne à un matériau les paramètres du brouillard, et le garde à jour ensuite.</summary>
    public void RegisterFog(ShaderMaterial material)
    {
        _fogReaders.Add(material);
        material.SetShaderParameter("fog_map", _fogTexture);
        material.SetShaderParameter("world_to_grid", new Projection(GlobalTransform.AffineInverse()));
        material.SetShaderParameter("hex_radius", _layout.CircumRadius);
        material.SetShaderParameter("map_offset", new Vector2(-_fogOrigin.Q, -_fogOrigin.R));
        material.SetShaderParameter("map_size", (float)_fogSize);
        material.SetShaderParameter("mist_color", _mistColor);
        DressForSeason(material);
        material.SetShaderParameter("softness", TileScale > 1f ? 1f : 0f);
    }

    /// <summary>Habille le sol et la végétation : teinte de la saison, neige posée, sol mouillé.</summary>
    public void SetSeason(Season season, float snow, float wet)
    {
        // Au pas de deux centièmes : inutile de tout régler à chaque image.
        (snow, wet) = (Mathf.Snapped(snow, 0.02f), Mathf.Snapped(wet, 0.02f));
        if ((season, snow, wet) == (_season, _snow, _wet))
        {
            return;
        }

        (_season, _snow, _wet) = (season, snow, wet);
        _fogReaders.ForEach(DressForSeason);
        if (_fogMaterial is not null)
        {
            _fogMaterial.NextPass = SnowCap;
            if (_towering is not null)
            {
                _towering.NextPass = SnowCap;
            }
        }

        // Un décor peut avoir été refait entre-temps (la cour de Hilda).
        _snowed.RemoveAll(d => !IsInstanceValid(d));
        _snowed.ForEach(Cap);
    }

    /// <summary>Décor posé à la main (hors du voile des terres inconnues) : il se couvre de neige comme les autres.</summary>
    public void LetSnowOn(Node3D decor)
    {
        _snowed.Add(decor);
        Cap(decor);
    }

    private void Cap(Node3D decor)
    {
        foreach (MeshInstance3D mesh in decor.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>())
        {
            mesh.MaterialOverlay = SnowCap;
        }
    }

    /// <summary>Pose les pavés d'une route.</summary>
    public void AddPaving(IReadOnlyList<Simulation.Town.Paver> pavers) => Terrain?.Pave(this, pavers);

    /// <summary>Le voile des terres inconnues, pour un décor posé à la main qui n'a pas encore été découvert.</summary>
    public Material Veil => _fogMaterial;

    /// <summary>Grand repère : son pied reste sous le voile des terres inconnues, sa cime dépasse.</summary>
    public void Tower(Node3D decor)
    {
        if (_towering is null)
        {
            _towering = new ShaderMaterial { Shader = GD.Load<Shader>("res://Assets/Shaders/fog_of_war.gdshader"), NextPass = SnowCap };
            _towering.SetShaderParameter("clear_above", 15f);
            RegisterFog(_towering);
        }

        foreach (MeshInstance3D mesh in decor.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>())
        {
            mesh.MaterialOverlay = _towering;
        }
    }

    private ShaderMaterial? _towering;

    private readonly List<Node3D> _snowed = new();

    /// <summary>La neige des toits, à dessiner par-dessus les constructions ; rien tant qu'il n'y en a pas.</summary>
    public ShaderMaterial? SnowCap
    {
        get
        {
            // Jamais en combat (tuiles à l'échelle 1) : elle cacherait les cases et la bordure d'où l'on fuit.
            if (_snow < 0.1f || TileScale <= 1f)
            {
                return null;
            }

            if (_snowCap is null)
            {
                _snowCap = new ShaderMaterial { Shader = GD.Load<Shader>("res://Assets/Shaders/snow_cap.gdshader") };
                RegisterFog(_snowCap);
            }

            return _snowCap;
        }
    }

    private ShaderMaterial? _snowCap;

    private void DressForSeason(ShaderMaterial material)
    {
        material.SetShaderParameter("snow_cover", _snow);
        material.SetShaderParameter("wetness", _wet);
        material.SetShaderParameter("season_tint", SeasonTint);
    }

    private Vector4 SeasonTint => _season switch
    {
        Season.Summer => new Vector4(0.92f, 0.96f, 0.36f, 0.35f),
        Season.Autumn => new Vector4(1.15f, 0.58f, 0.18f, 0.8f),
        Season.Winter => new Vector4(0.80f, 0.74f, 0.60f, 0.6f),
        _ => new Vector4(1f, 1f, 1f, 0f),
    };

    private Season _season;
    private float _snow;
    private float _wet;

    /// <summary>Couleur de la brume (terres inconnues), selon l'heure du jour.</summary>
    public void SetMistColor(Color color)
    {
        if (color.IsEqualApprox(_mistColor))
        {
            return;
        }

        _mistColor = color;
        foreach (ShaderMaterial material in _fogReaders)
        {
            material.SetShaderParameter("mist_color", color);
        }
    }

    private Vector3 CellToLocal(HexCoord hex)
    {
        System.Numerics.Vector2 center = _layout.HexToWorld(hex);
        // Buttes du combat (§7.5) : chaque niveau de hauteur surélève la tuile, et ce qui s'y tient.
        float height = Terrain?.HeightAt(center) ?? (_map.TryGet(hex, out HexCell cell) ? cell.Height * HeightStep : 0f);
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
        Material = OverlayMaterial(_layout.TileWidth * 0.5f * sizeRatio, color),
    };

    private static ShaderMaterial OverlayMaterial(float apothem, Color color)
    {
        var material = new ShaderMaterial { Shader = GD.Load<Shader>("res://Assets/Shaders/hex_overlay.gdshader") };
        material.SetShaderParameter("apothem", apothem);
        material.SetShaderParameter("tint", color);
        return material;
    }

    /// <summary>
    /// Récupère le maillage d'un modèle importé (.gltf / .glb). Les tuiles et décors
    /// ne contiennent qu'un maillage, sans transformation : on peut le réutiliser tel quel.
    /// </summary>
    public static Mesh? LoadMesh(string path)
        => Loaded.TryGetValue(path, out Mesh? known) ? known : Loaded[path] = ReadMesh(path);

    // Gardés d'un combat à l'autre : relire les tuiles et les rochers arrêtait l'image à chaque début de combat.
    private static readonly Dictionary<string, Mesh?> Loaded = new();

    /// <summary>Lit d'avance tout ce qui garnit un terrain de combat.</summary>
    public static void Prepare()
    {
        foreach (string path in FeatureModels.Values.SelectMany(v => v.Select(m => m.Path)).Concat(CaveRocks.Select(m => m.Path)).Concat(PavedTiles).Concat(DirtTiles).Concat(CaveTiles).Concat(GrassTiles).Concat(ArenaScenery.Trees).Concat(ArenaScenery.Hills).Append(WaterTile).Distinct())
        {
            LoadMesh(path);
        }
    }

    private static Mesh? ReadMesh(string path)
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
