using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Simulation.Hex;
using Isekai.Simulation.World;
using Vec2 = System.Numerics.Vector2;

namespace Isekai.Presentation.World;

/// <summary>
/// Paysage continu de l'exploration (§5) : un seul sol par chunk, avec relief, chemins, berges,
/// forêts, herbes et eau. Les dalles n'apparaissent plus ; elles ne servent qu'aux règles.
/// </summary>
/// <remarks>
/// <para>
/// Le relief vient de <see cref="TerrainRelief"/> (logique pure). Le sol est découpé en petits
/// triangles à facettes nettes, coloriés par sommet. Le décor (arbres, rochers, herbes) est
/// regroupé en MultiMesh : une commande de dessin par modèle et par matière.
/// </para>
/// <para>
/// Le brouillard de guerre est calculé dans les shaders du sol et du décor : la grille leur donne
/// la texture (<see cref="HexGridView.RegisterFog"/>).
/// </para>
/// </remarks>
public sealed class WorldTerrain
{
    // Nombre de divisions du sol par dalle : des facettes d'environ 1,2 m.
    private const int Divisions = 8;

    /// <summary>Cercle laissé libre au centre d'une dalle, où se tiennent les monstres et les groupes.</summary>
    private const float ClearHeart = 2.3f;

    private const string Nature = "res://Assets/Models/Generated/nature/";

    // Les personnages font 1,8 m : un sapin adulte les dépasse de cinq à dix fois, avec quelques jeunes au milieu.
    // Arbres et rochers : modèle, échelle minimale et maximale, rayon du tronc à l'échelle 1.
    private static readonly (string Path, float Min, float Max, float Radius)[] Conifers =
    {
        (Nature + "pine_a.glb", 9.5f, 18f, 0.045f),
        (Nature + "pine_b.glb", 9.5f, 18f, 0.045f),
        (Nature + "pine_a.glb", 3.2f, 8f, 0.045f),
    };

    private static readonly (string Path, float Min, float Max, float Radius)[] Broadleaves =
    {
        (Nature + "broadleaf_a.glb", 8f, 13.5f, 0.05f),
        (Nature + "broadleaf_b.glb", 8f, 13.5f, 0.05f),
    };

    private static readonly (string Path, float Min, float Max, float Radius)[] Rocks =
    {
        (Nature + "rock_a.glb", 2.5f, 9f, 0.15f),
        (Nature + "rock_b.glb", 2.5f, 9f, 0.15f),
        (Nature + "rock_c.glb", 2.5f, 9f, 0.15f),
        (Nature + "rock_d.glb", 2.5f, 9f, 0.15f),
    };

    // Couleurs du sol (linéaires) : verts mousse et bruns, plutôt qu'un vert vif de jouet.
    private static readonly Color Meadow = new(0.095f, 0.135f, 0.045f);
    private static readonly Color DryMeadow = new(0.165f, 0.150f, 0.066f);
    private static readonly Color ForestFloor = new(0.072f, 0.070f, 0.036f);
    private static readonly Color Stone = new(0.170f, 0.175f, 0.190f);
    private static readonly Color Dirt = new(0.156f, 0.134f, 0.096f);
    /// <summary>Couleur des herbes hautes (sRGB, comme dans un shader).</summary>
    public static readonly Color GrassTint = new(0.47f, 0.52f, 0.24f);

    private static readonly Color Shore = new(0.130f, 0.108f, 0.075f);

    private readonly HexGridView _grid;
    private readonly TerrainRelief _relief;
    private readonly System.Func<HexCoord, bool> _keepClear;
    private readonly Rect2 _floor;
    private readonly IReadOnlyList<(Vec2 Center, float Radius)> _slabs;
    private readonly System.Func<IEnumerable<(Vec2 Center, float Radius)>> _solids;
    private readonly ShaderMaterial _groundMaterial;
    private readonly ShaderMaterial _waterMaterial;
    private readonly ShaderMaterial _grassMaterial;
    private readonly ShaderMaterial _detailMaterial;

    /// <summary>Décor de sol des chunks posés : de quoi l'afficher ou le retirer quand l'option change.</summary>
    private readonly Dictionary<Node3D, Draft> _fields = new();
    private Foliage _foliage = Foliage.Sparse;
    private readonly Dictionary<Material, ShaderMaterial> _converted = new();
    private readonly Dictionary<string, Mesh?> _meshes = new();
    private readonly Dictionary<HexCoord, List<(Vec2 Center, float Radius)>> _trunks = new();
    private readonly Node3D _mist;
    private readonly Mesh _tuft;

    /// <param name="grid">Grille qui affiche ce paysage (et fournit le brouillard).</param>
    /// <param name="relief">Relief du monde.</param>
    /// <param name="keepClear">Dalles sans arbre ni rocher (village, camp).</param>
    /// <param name="floor">Plancher du centre de formation : l'herbe ne le traverse pas.</param>
    /// <param name="slabs">Sols de pierre ronds (sanctuaires) : pas d'herbe non plus.</param>
    /// <param name="solids">Ce qui est posé dans le monde (tours, lampadaires, ruines) : aucun arbre ni rocher au travers.</param>
    public WorldTerrain(HexGridView grid, TerrainRelief relief, System.Func<HexCoord, bool> keepClear, Rect2 floor, IReadOnlyList<(Vec2 Center, float Radius)> slabs, System.Func<IEnumerable<(Vec2 Center, float Radius)>> solids)
    {
        _solids = solids;
        _grid = grid;
        _relief = relief;
        _keepClear = keepClear;
        _floor = floor;
        _slabs = slabs;
        _groundMaterial = NewMaterial("world_ground");
        _waterMaterial = NewMaterial("world_water");
        _grassMaterial = NewMaterial("world_prop");
        _grassMaterial.SetShaderParameter("tint", GrassTint);
        _grassMaterial.SetShaderParameter("sway", 0.16f);
        _grassMaterial.SetShaderParameter("ground_lit", true);
        _detailMaterial = NewMaterial("world_detail");
        _tuft = BuildTuft();
        _mist = BuildMist();
        grid.AddChild(_mist);
    }

    private bool IsFloored(Vec2 at) => _floor.HasPoint(new Vector2(at.X, at.Y)) || _slabs.Any(s => Vec2.DistanceSquared(s.Center, at) < s.Radius * s.Radius);

    public TerrainRelief Relief => _relief;

    public float HeightAt(Vec2 point) => _relief.HeightAt(point);

    /// <summary>Sol sous la surface de l'eau : on ne s'y tient pas.</summary>
    public bool IsUnderWater(Vec2 point) => _relief.HeightAt(point) < TerrainRelief.WaterLevel + 0.1f;

    /// <summary>Un tronc ou un rocher est-il à cet endroit ?</summary>
    public bool HitsTrunk(Vec2 point, HexCoord cell, float radius)
        => HexCoord.Range(cell, 1).Any(c => _trunks.TryGetValue(c, out List<(Vec2 Center, float Radius)>? trunks) && trunks.Any(t => Vec2.Distance(t.Center, point) < t.Radius + Roots + radius));

    /// <summary>Les racines dépassent un peu du tronc.</summary>
    private const float Roots = 0.3f;

    /// <summary>Les dalles dont un arbre ou un rocher déjà planté traverse quelque chose posé depuis.</summary>
    public List<HexCoord> Overgrown()
    {
        List<(Vec2 Center, float Radius)> solids = _solids().ToList();
        return _trunks.Where(t => t.Value.Any(trunk => solids.Any(s => Vec2.Distance(s.Center, trunk.Center) < s.Radius + trunk.Radius + (trunk.Radius < BoughsBelow ? Boughs : 0f)))).Select(t => t.Key).ToList();
    }

    /// <summary>Largeur des branches basses autour d'un tronc, à garder loin des murs et des lampes.</summary>
    private const float Boughs = 1.5f;

    /// <summary>Un tronc est toujours plus fin que cela ; au-dessus, c'est un rocher.</summary>
    private const float BoughsBelow = 0.9f;

    /// <summary>Repousse un marcheur hors des troncs et des rochers : il glisse autour au lieu de buter.</summary>
    public Vec2 PushOut(Vec2 point, HexCoord cell, float agentRadius)
    {
        foreach (HexCoord near in cell.Neighbors().Append(cell))
        {
            if (!_trunks.TryGetValue(near, out List<(Vec2 Center, float Radius)>? trunks))
            {
                continue;
            }

            foreach ((Vec2 center, float radius) in trunks)
            {
                Vec2 away = point - center;
                float distance = away.Length();
                float reach = radius + agentRadius;
                if (distance < reach)
                {
                    point = distance < 0.01f ? center + new Vec2(reach, 0f) : center + away / distance * reach;
                }
            }
        }

        return point;
    }

    /// <summary>Les nappes de brume suivent le héros.</summary>
    public void SetFocus(Vector3 hero)
    {
        _mist.Position = new Vector3(hero.X, 0f, hero.Z);
        _detailMaterial.SetShaderParameter("hero", hero);
        _waterMaterial.SetShaderParameter("hero", hero);
        // Le feuillage entre la caméra et le héros s'efface : on ne le perd jamais de vue en forêt.
        foreach (ShaderMaterial material in _converted.Values)
        {
            material.SetShaderParameter("hero", hero + (Vector3.Up * 1.1f));
        }
    }

    /// <summary>
    /// Un morceau de paysage calculé, prêt à poser. Le calcul (relief, places des arbres et des herbes) est pur et prend
    /// l'essentiel du temps : il peut se faire à côté du jeu, pendant qu'on marche.
    /// </summary>
    public sealed class Draft
    {
        internal (Vector3[] Vertices, Vector3[] Normals, Color[] Colors, Vector2[] Roads) Ground;
        internal Vector3[] Water = System.Array.Empty<Vector3>();
        internal readonly Dictionary<string, float[]> Props = new();
        internal float[] Grass = System.Array.Empty<float>();

        /// <summary>Herbe rase, par carrés de deux dalles sur deux : seuls les plus proches se dessinent.</summary>
        internal readonly List<(Vector3 Center, float[] Places)> Lawn = new();
        internal float[] Flowers = System.Array.Empty<float>(), Leaves = System.Array.Empty<float>(), Pebbles = System.Array.Empty<float>();
        internal readonly Dictionary<HexCoord, List<(Vec2 Center, float Radius)>> Trunks = new();
    }

    /// <summary>
    /// Prépare le calcul d'un chunk. Ce qui dépend du jeu est lu tout de suite ; la fonction rendue ne touche plus à rien
    /// et peut tourner n'importe où.
    /// </summary>
    public System.Func<Draft> Plan(IReadOnlyCollection<HexCoord> cells)
    {
        List<(HexCoord Cell, HexCell Content, bool Clear)> land = cells
            .Select(c => _grid.Map.TryGet(c, out HexCell content) ? (Cell: c, Content: content, Clear: _keepClear(c)) : (Cell: c, Content: new HexCell(HexTerrain.Water), Clear: true)).ToList();
        List<(Vec2 Center, float Radius)> solids = _solids().ToList();
        int minQ = cells.Min(c => c.Q), maxQ = cells.Max(c => c.Q), minR = cells.Min(c => c.R), maxR = cells.Max(c => c.R);
        return () =>
        {
            var draft = new Draft { Ground = ShapeGround(minQ, maxQ, minR, maxR) };
            ScatterDecor(draft, land, solids);
            SowDetail(draft, land);
            if (land.Any(l => l.Content.Terrain == HexTerrain.Water))
            {
                draft.Water = ShapeWater(minQ, maxQ, minR, maxR);
            }

            return draft;
        };
    }

    /// <summary>Pose un chunk calculé dans <paramref name="parent"/>.</summary>
    public void Build(Node3D parent, Draft draft)
    {
        parent.AddChild(new MeshInstance3D { Name = "Ground", Mesh = MeshOf(draft.Ground.Vertices, draft.Ground.Normals, draft.Ground.Colors, draft.Ground.Roads), MaterialOverride = _groundMaterial });
        foreach ((HexCoord cell, List<(Vec2 Center, float Radius)> trunks) in draft.Trunks)
        {
            _trunks[cell] = trunks;
        }

        foreach ((string path, float[] transforms) in draft.Props)
        {
            if (PropMesh(path) is { } mesh)
            {
                parent.AddChild(Batch(path.GetFile().GetBaseName(), mesh, transforms, shadows: true));
            }
        }

        _fields[parent] = draft;
        Grow(parent, draft);

        if (draft.Water.Length > 0)
        {
            Mesh water = MeshOf(draft.Water, Enumerable.Repeat(Vector3.Up, draft.Water.Length).ToArray());
            parent.AddChild(new MeshInstance3D { Name = "Water", Mesh = water, MaterialOverride = _waterMaterial, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        }
    }

    /// <summary>Pose les pavés d'une route : des lots d'une trentaine de mètres, invisibles de loin.</summary>
    public void Pave(Node3D parent, IReadOnlyList<Simulation.Town.Paver> pavers)
    {
        _pavedMaterial ??= Town.VillagePaving.Dress(NewMaterial("world_prop"));
        foreach (IGrouping<(int, int), Simulation.Town.Paver> square in pavers.GroupBy(p => (Mathf.FloorToInt(p.Position.X / 30f), Mathf.FloorToInt(p.Position.Y / 30f))))
        {
            List<Transform3D> stones = Town.VillagePaving.Lay(square, square.Key.GetHashCode(), Lie);
            Vector3 middle = stones.Aggregate(Vector3.Zero, (sum, s) => sum + s.Origin) / stones.Count;
            MultiMeshInstance3D batch = Batch("RoadPaving", Town.VillagePaving.Stone, stones.ConvertAll(s => new Transform3D(s.Basis, s.Origin - middle)), shadows: false);
            batch.Position = middle;
            batch.MaterialOverride = _pavedMaterial;
            batch.VisibilityRangeEnd = 110f;
            parent.AddChild(batch);
        }

        // La hauteur du sol et sa pente : une pierre à plat sur un talus aurait un bord en l'air.
        (float Height, Vector3 Up) Lie(Vec2 at)
        {
            const float step = 0.6f;
            float slopeX = _relief.HeightAt(at + new Vec2(step, 0f)) - _relief.HeightAt(at - new Vec2(step, 0f));
            float slopeZ = _relief.HeightAt(at + new Vec2(0f, step)) - _relief.HeightAt(at - new Vec2(0f, step));
            return (_relief.HeightAt(at), new Vector3(-slopeX, 2f * step, -slopeZ).Normalized());
        }
    }

    private ShaderMaterial? _pavedMaterial;

    /// <summary>L'option « herbe » a changé : les chunks déjà posés suivent.</summary>
    public void SetFoliage(Foliage foliage)
    {
        if (_foliage == foliage)
        {
            return;
        }

        _foliage = foliage;
        foreach ((Node3D chunk, Draft draft) in _fields.ToList())
        {
            if (!GodotObject.IsInstanceValid(chunk) || chunk.IsQueuedForDeletion())
            {
                _fields.Remove(chunk);
                continue;
            }

            Grow(chunk, draft);
        }
    }

    /// <summary>Le chunk s'en va : son herbe n'a plus à être gardée.</summary>
    public void Uproot(Node3D chunk) => _fields.Remove(chunk);

    private void Grow(Node3D chunk, Draft draft)
    {
        if (chunk.GetNodeOrNull("Field") is { } old)
        {
            chunk.RemoveChild(old);
            old.QueueFree();
        }

        var field = new Node3D { Name = "Field" };
        chunk.AddChild(field);
        if (_foliage != Foliage.None && draft.Grass.Length > 0)
        {
            MultiMeshInstance3D tall = Batch("Grass", _tuft, draft.Grass, shadows: false);
            tall.MaterialOverride = _grassMaterial;
            field.AddChild(tall);
        }

        if (_foliage != Foliage.Full)
        {
            return;
        }

        foreach ((Vector3 center, float[] places) in draft.Lawn)
        {
            // Le carré entier disparaît d'un coup au loin ; le shader a déjà réduit ses brins à rien.
            MultiMeshInstance3D lawn = GroundDetail.Batch("Lawn", GroundDetail.Blades, places, _detailMaterial);
            lawn.VisibilityRangeEnd = GroundDetail.Reach + 16f;
            field.AddChild(lawn);
        }

        foreach ((string name, ArrayMesh mesh, float[] places) in new[] { ("Flowers", GroundDetail.Flower, draft.Flowers), ("Leaves", GroundDetail.Leaf, draft.Leaves), ("Pebbles", GroundDetail.Pebble, draft.Pebbles) })
        {
            if (places.Length > 0)
            {
                field.AddChild(GroundDetail.Batch(name, mesh, places, _detailMaterial));
            }
        }
    }

    /// <summary>Couleur du sol en un point (linéaire), sans les petites variations : celle que prend l'herbe à son pied.</summary>
    public Color GroundTone(Vec2 at) => GroundColor(_relief.Sample(at) with { Road = 0f, Water = 0f }, 0.5f, at);

    /// <summary>Sème le petit décor : herbe rase partout où le sol est vert, fleurs par nappes, feuilles sous les arbres, cailloux au bord des chemins.</summary>
    private void SowDetail(Draft draft, IReadOnlyList<(HexCoord Cell, HexCell Content, bool Clear)> land)
    {
        var lawns = new Dictionary<(int, int), (Vector3 Sum, List<float> Places)>();
        List<float> flowers = new(), leaves = new(), pebbles = new();
        foreach ((HexCoord cell, HexCell content, bool _) in land)
        {
            if (content.Terrain == HexTerrain.Water)
            {
                continue;
            }

            uint state = ProceduralTerrain.Hash(cell.Q, cell.R, 1777) | 1u;
            float Next()
            {
                state ^= state << 13;
                state ^= state >> 17;
                state ^= state << 5;
                return (state & 0xFFFFFF) / (float)0x1000000;
            }

            bool woods = content.Feature == HexFeature.Trees;
            Vec2 center = _grid.Layout.HexToWorld(cell);
            Vec2 Spot(Vec2 around, float radius)
            {
                float angle = Next() * Mathf.Tau, distance = Mathf.Sqrt(Next()) * radius;
                return around + (new Vec2(Mathf.Cos(angle), Mathf.Sin(angle)) * distance);
            }

            void Plant(List<float> into, Vec2 at, float height, float size, float tall, Color tone, float tilt = 0f)
                => GroundDetail.Add(into, new Transform3D(new Basis(Vector3.Up, Next() * Mathf.Tau) * new Basis(Vector3.Right, tilt) * Basis.FromScale(new Vector3(size, size * tall, size)), new Vector3(at.X, height, at.Y)), tone);

            (int, int) square = (Mathf.FloorToInt(cell.Q / 2f), Mathf.FloorToInt(cell.R / 2f));
            if (!lawns.TryGetValue(square, out (Vector3 Sum, List<float> Places) lawn))
            {
                lawn = (Vector3.Zero, new List<float>());
            }

            for (int i = 0; i < (woods ? 100 : 270); i++)
            {
                Vec2 at = Spot(center, _grid.Layout.CircumRadius);
                double patch = ProceduralTerrain.Noise(at.X / 6.0, at.Y / 6.0, 818);
                // Des clairières dans l'herbe : un tapis parfait ferait gazon.
                if (patch < 0.26 + (0.16 * Next()) || IsFloored(at))
                {
                    continue;
                }

                GroundSample ground = _relief.Sample(at);
                if (ground.Water > 0.2f || ground.Road > 0.12f + (0.1f * Next()) || ground.Rock > 0.6f)
                {
                    continue;
                }

                Color tone = GroundColor(ground, 0.35f + (0.3f * Next()), at);
                Plant(lawn.Places, at, ground.Height - 0.02f, Mathf.Lerp(0.8f, 1.5f, Next()), Mathf.Lerp(0.5f, 1.05f, (float)patch * Next()), tone);
                // Une nappe a sa couleur ; elle se serre en son cœur.
                double bloom = ProceduralTerrain.Noise(at.X / 9.0, at.Y / 9.0, 929);
                if (!woods && bloom > 0.62 && Next() < (bloom - 0.55) * 1.6)
                {
                    double hue = ProceduralTerrain.Noise(at.X / 31.0, at.Y / 31.0, 57);
                    Vec2 near = at + new Vec2(Next() - 0.5f, Next() - 0.5f);
                    Plant(flowers, near, _relief.HeightAt(near) - 0.02f, Mathf.Lerp(0.8f, 1.35f, Next()), Mathf.Lerp(0.8f, 1.3f, Next()), GroundDetail.Petals[hue < 0.42 ? 0 : hue < 0.56 ? 1 : 2] * (0.8f + (0.35f * Next())));
                }
            }

            lawns[square] = (lawn.Sum + new Vector3(center.X, _relief.HeightAt(center), center.Y), lawn.Places);
            for (int i = 0; i < (woods ? 60 : 0); i++)
            {
                Vec2 at = Spot(center, _grid.Layout.CircumRadius);
                GroundSample ground = _relief.Sample(at);
                if (ground.Water < 0.15f && ground.Road < 0.6f)
                {
                    Plant(leaves, at, ground.Height + 0.015f, Mathf.Lerp(0.7f, 1.5f, Next()), 1f, GroundDetail.DeadLeaves[(int)(Next() * 3f) % 3], (Next() - 0.5f) * 0.5f);
                }
            }

            for (int i = 0; i < 26; i++)
            {
                Vec2 at = Spot(center, _grid.Layout.CircumRadius);
                GroundSample ground = _relief.Sample(at);
                bool verge = ground.Road is > 0.06f and < 0.55f, bank = ground.Water is > 0.10f and < 0.3f;
                if ((verge || bank || (ground.Rock > 0.45f && Next() < 0.5f)) && !IsFloored(at))
                {
                    float size = Next();
                    Plant(pebbles, at, ground.Height - 0.02f, Mathf.Lerp(0.5f, 1.9f, size * size), Mathf.Lerp(0.7f, 1.1f, Next()), Stone.Lerp(Dirt, Next() * 0.6f) * (0.8f + (0.5f * Next())));
                }
            }
        }

        foreach ((Vector3 sum, List<float> places) in lawns.Values.Where(l => l.Places.Count > 0))
        {
            draft.Lawn.Add((sum / 4f, places.ToArray()));
        }

        (draft.Flowers, draft.Leaves, draft.Pebbles) = (flowers.ToArray(), leaves.ToArray(), pebbles.ToArray());
    }

    private static ArrayMesh MeshOf(Vector3[] vertices, Vector3[] normals, Color[]? colors = null, Vector2[]? roads = null)
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = vertices;
        arrays[(int)Mesh.ArrayType.Normal] = normals;
        if (colors is not null)
        {
            arrays[(int)Mesh.ArrayType.Color] = colors;
        }

        if (roads is not null)
        {
            // Pas une texture : la place du point en travers du chemin, que le shader dessine net (ornières, bords).
            arrays[(int)Mesh.ArrayType.TexUV] = roads;
        }

        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    public void Forget(IEnumerable<HexCoord> cells)
    {
        foreach (HexCoord cell in cells)
        {
            _trunks.Remove(cell);
        }
    }

    // ───────────────────────────── Sol ─────────────────────────────

    /// <summary>Point du plan aux coordonnées axiales fractionnaires (q, r).</summary>
    private Vec2 AxialToPlane(float q, float r)
    {
        Vec2 origin = _grid.Layout.HexToWorld(HexCoord.Zero);
        Vec2 alongQ = _grid.Layout.HexToWorld(new HexCoord(1, 0)) - origin;
        Vec2 alongR = _grid.Layout.HexToWorld(new HexCoord(0, 1)) - origin;
        return origin + alongQ * q + alongR * r;
    }

    private (Vector3[] Vertices, Vector3[] Normals, Color[] Colors, Vector2[] Roads) ShapeGround(int minQ, int maxQ, int minR, int maxR)
    {
        // Le chunk est un losange en coordonnées axiales : une grille régulière dans ce repère se
        // raccorde exactement avec celle des chunks voisins (mêmes points, même relief).
        int columns = (maxQ - minQ + 1) * Divisions;
        int rows = (maxR - minR + 1) * Divisions;
        var points = new Vector3[columns + 1, rows + 1];
        var colors = new Color[columns + 1, rows + 1];
        var lanes = new Vector2[columns + 1, rows + 1];
        for (int x = 0; x <= columns; x++)
        {
            for (int y = 0; y <= rows; y++)
            {
                // Coordonnées entières globales du sommet : le tremblé est le même des deux côtés d'une couture.
                int gx = minQ * Divisions + x;
                int gy = minR * Divisions + y;
                uint hash = ProceduralTerrain.Hash(gx, gy, 77);
                float jitterQ = ((hash & 0xFF) / 255f - 0.5f) * 0.55f;
                float jitterR = (((hash >> 8) & 0xFF) / 255f - 0.5f) * 0.55f;
                Vec2 at = AxialToPlane((gx + jitterQ) / Divisions - 0.5f, (gy + jitterR) / Divisions - 0.5f);
                GroundSample ground = _relief.Sample(at);
                points[x, y] = new Vector3(at.X, ground.Height, at.Y);
                colors[x, y] = GroundColor(ground, ((hash >> 16) & 0xFF) / 255f, at);
                lanes[x, y] = new Vector2(ground.Across, ground.Wear * (1f - (0.6f * ground.Paved)));
            }
        }

        int count = columns * rows * 6;
        var vertices = new Vector3[count];
        var normals = new Vector3[count];
        var tints = new Color[count];
        var roads = new Vector2[count];
        int i = 0;

        // D'un sommet à l'autre, l'écart passe d'un bord à l'autre du chemin : y a-t-il vraiment un milieu entre les deux ? Entre
        // deux chemins voisins, non ; sans cette question, un faux sentier en zigzag se dessinait à mi-distance (31/12/2026).
        bool Crosses((int X, int Y) a, (int X, int Y) b)
        {
            Vector2 one = lanes[a.X, a.Y], two = lanes[b.X, b.Y];
            if (one.X * two.X >= 0f || (one.Y <= 0f && two.Y <= 0f))
            {
                return true;
            }

            Vector3 middle = (points[a.X, a.Y] + points[b.X, b.Y]) / 2f;
            return Mathf.Abs(Mathf.Abs(_relief.Sample(new Vec2(middle.X, middle.Z)).Across) - Mathf.Abs((one.X + two.X) / 2f)) < 0.35f;
        }

        void Triangle(int ax, int ay, int bx, int by, int cx, int cy)
        {
            Vector3 a = points[ax, ay], b = points[bx, by], c = points[cx, cy];
            Vector3 normal = (c - a).Cross(b - a).Normalized();
            // Les pentes raides montrent la terre et la roche.
            float steep = Mathf.Clamp((0.86f - normal.Y) * 4f, 0f, 0.85f);
            bool whole = Crosses((ax, ay), (bx, by)) && Crosses((bx, by), (cx, cy)) && Crosses((cx, cy), (ax, ay));
            foreach ((Vector3 p, Color tint, Vector2 lane) in new[] { (a, colors[ax, ay], lanes[ax, ay]), (b, colors[bx, by], lanes[bx, by]), (c, colors[cx, cy], lanes[cx, cy]) })
            {
                vertices[i] = p;
                normals[i] = normal;
                roads[i] = whole ? lane : lane with { X = Mathf.Abs(lane.X) };
                tints[i++] = tint.Lerp(Stone.Lerp(Dirt, 0.45f), steep);
            }
        }

        for (int x = 0; x < columns; x++)
        {
            for (int y = 0; y < rows; y++)
            {
                // Diagonale alternée : pas de rayures dans le relief. Sens horaire vu de dessus (face visible de Godot).
                if (((x + y) & 1) == 0)
                {
                    Triangle(x, y, x + 1, y, x + 1, y + 1);
                    Triangle(x, y, x + 1, y + 1, x, y + 1);
                }
                else
                {
                    Triangle(x, y, x + 1, y, x, y + 1);
                    Triangle(x + 1, y, x + 1, y + 1, x, y + 1);
                }
            }
        }

        return (vertices, normals, tints, roads);
    }

    private static Color GroundColor(GroundSample ground, float random, Vec2 at)
    {
        // Prairie : du vert mousse à l'herbe sèche, par grandes nappes.
        float dry = (float)ProceduralTerrain.Noise(at.X / 23.0, at.Y / 23.0, 4242);
        Color color = Meadow.Lerp(DryMeadow, Mathf.SmoothStep(0.35f, 0.85f, dry));
        color = color.Lerp(ForestFloor, Mathf.SmoothStep(0.25f, 0.75f, ground.Forest) * 0.9f);
        color = color.Lerp(Stone, Mathf.SmoothStep(0.35f, 0.9f, ground.Rock) * (0.35f + 0.4f * random));
        color = color.Lerp(DryMeadow.Lerp(Stone, 0.35f), Mathf.SmoothStep(0.5f, 1f, ground.Hill) * 0.6f);
        color = color.Lerp(Dirt.Lerp(Stone, 0.55f * ground.Paved), ground.Road * (0.8f + 0.2f * random));
        color = color.Lerp(Shore, Mathf.SmoothStep(0.16f, 0.42f, ground.Water));
        return color * (0.86f + 0.28f * random);
    }

    private Vector3[] ShapeWater(int minQ, int maxQ, int minR, int maxR)
    {
        const int step = 5;
        int columns = (maxQ - minQ + 1) * step;
        int rows = (maxR - minR + 1) * step;
        var vertices = new List<Vector3>();
        Vector3 At(int x, int y)
        {
            Vec2 p = AxialToPlane(minQ - 0.5f + x / (float)step, minR - 0.5f + y / (float)step);
            return new Vector3(p.X, TerrainRelief.WaterLevel, p.Y);
        }

        for (int x = 0; x < columns; x++)
        {
            for (int y = 0; y < rows; y++)
            {
                // L'eau n'est posée que là où il y en a : pas de nappe cachée sous tout le chunk.
                Vector3 middle = At(x, y).Lerp(At(x + 1, y + 1), 0.5f);
                if (_relief.Sample(new Vec2(middle.X, middle.Z)).Water < 0.08f)
                {
                    continue;
                }

                vertices.AddRange(new[] { At(x, y), At(x + 1, y), At(x + 1, y + 1), At(x, y), At(x + 1, y + 1), At(x, y + 1) });
            }
        }

        return vertices.ToArray();
    }

    // ───────────────────────────── Décor ─────────────────────────────

    private void ScatterDecor(Draft draft, IReadOnlyList<(HexCoord Cell, HexCell Content, bool Clear)> land, IReadOnlyList<(Vec2 Center, float Radius)> solids)
    {
        var placements = new Dictionary<string, List<Transform3D>>();
        var grass = new List<Transform3D>();
        foreach ((HexCoord cell, HexCell content, bool clear) in land)
        {
            if (content.Terrain == HexTerrain.Water)
            {
                continue;
            }

            uint state = ProceduralTerrain.Hash(cell.Q, cell.R, 991) | 1u;
            float Next()
            {
                // Petit générateur xorshift : même décor à chaque chargement.
                state ^= state << 13;
                state ^= state >> 17;
                state ^= state << 5;
                return (state & 0xFFFFFF) / (float)0x1000000;
            }

            Vec2 center = _grid.Layout.HexToWorld(cell);
            var trunks = new List<(Vec2 Center, float Radius)>();
            draft.Trunks[cell] = trunks;
            List<(Vec2 Center, float Radius)> near = solids.Where(s => Vec2.Distance(s.Center, center) < s.Radius + _grid.Layout.CircumRadius + 3f).ToList();

            void Scatter((string Path, float Min, float Max, float Radius)[] models, int count, float gap, bool sink = false)
            {
                for (int i = 0; i < count; i++)
                {
                    (string path, float min, float max, float radius) = models[(int)(Next() * models.Length) % models.Length];
                    float size = Mathf.Lerp(min, max, sink ? Next() * Next() : Next());
                    // Quelques essais pour une place libre, hors du cœur de la dalle, de l'eau et des chemins.
                    for (int attempt = 0; attempt < 6; attempt++)
                    {
                        float angle = Next() * Mathf.Tau;
                        float distance = Mathf.Lerp(ClearHeart, _grid.Layout.CircumRadius, Mathf.Sqrt(Next()));
                        Vec2 at = center + new Vec2(Mathf.Cos(angle), Mathf.Sin(angle)) * distance;
                        GroundSample ground = _relief.Sample(at);
                        if (_relief.IsCleared(at) || ground.Water > 0.18f || ground.Road > 0.15f || trunks.Any(t => Vec2.Distance(t.Center, at) < gap)
                            || near.Any(s => Vec2.Distance(s.Center, at) < s.Radius + (radius * size) + (sink ? 0f : Boughs)))
                        {
                            continue;
                        }

                        Basis basis = new Basis(Vector3.Up, Next() * Mathf.Tau).Scaled(new Vector3(size, size * Mathf.Lerp(0.92f, 1.12f, Next()), size));
                        if (!placements.TryGetValue(path, out List<Transform3D>? list))
                        {
                            placements[path] = list = new List<Transform3D>();
                        }

                        list.Add(new Transform3D(basis, new Vector3(at.X, ground.Height - (sink ? size * 0.05f : 0.12f), at.Y)));
                        trunks.Add((at, radius * size));
                        break;
                    }
                }
            }

            if (!clear)
            {
                switch (content.Feature)
                {
                    case HexFeature.Trees:
                        // Chaque bois a son essence dominante.
                        bool pines = ProceduralTerrain.Noise(cell.Q / 3.0, cell.R / 3.0, 313) < 0.62;
                        Scatter(pines ? Conifers : Broadleaves, 6 + (int)(Next() * 3), 2.7f);
                        Scatter(pines ? Broadleaves : Conifers, 1, 3f);
                        Scatter(Rocks, 1, 1.5f, sink: true);
                        break;
                    case HexFeature.Rock:
                        Scatter(Rocks, 7, 1.2f, sink: true);
                        Scatter(Conifers, 1 + (int)(Next() * 2), 2f);
                        break;
                    case HexFeature.Hill:
                        Scatter(Conifers, 2 + (int)(Next() * 2), 2f);
                        Scatter(Rocks, 3, 1.5f, sink: true);
                        break;
                    default:
                        Scatter(Next() < 0.5f ? Conifers : Broadleaves, Next() < 0.4f ? 1 : 0, 2f);
                        Scatter(Rocks, Next() < 0.3f ? 1 : 0, 2f, sink: true);
                        break;
                }
            }

            // Herbes hautes, par touffes serrées ; rares sous les arbres, absentes des chemins.
            int tufts = clear ? 40 : content.Feature == HexFeature.Trees ? 40 : 110;
            for (int i = 0; i < tufts; i++)
            {
                float angle = Next() * Mathf.Tau;
                float distance = Mathf.Sqrt(Next()) * _grid.Layout.CircumRadius;
                Vec2 at = center + new Vec2(Mathf.Cos(angle), Mathf.Sin(angle)) * distance;
                GroundSample ground = _relief.Sample(at);
                // Un bruit regroupe les touffes en nappes : un tapis régulier ferait gazon.
                if (ground.Water > 0.2f || ground.Road > 0.1f || IsFloored(at) || ProceduralTerrain.Noise(at.X / 4.0, at.Y / 4.0, 616) < 0.42)
                {
                    continue;
                }

                float size = Mathf.Lerp(0.55f, 1.25f, Next());
                grass.Add(new Transform3D(new Basis(Vector3.Up, Next() * Mathf.Tau).Scaled(new Vector3(size, size * Mathf.Lerp(0.7f, 1.3f, Next()), size)), new Vector3(at.X, ground.Height - 0.03f, at.Y)));
            }
        }

        foreach ((string path, List<Transform3D> transforms) in placements)
        {
            draft.Props[path] = Pack(transforms);
        }

        draft.Grass = Pack(grass);
    }

    /// <summary>Les places, au format qu'attend la carte graphique : douze nombres chacune, d'un seul envoi.</summary>
    private static float[] Pack(List<Transform3D> transforms)
    {
        var packed = new float[transforms.Count * 12];
        int i = 0;
        foreach (Transform3D t in transforms)
        {
            foreach ((Vector3 row, float at) in new[] { (t.Basis.Row0, t.Origin.X), (t.Basis.Row1, t.Origin.Y), (t.Basis.Row2, t.Origin.Z) })
            {
                (packed[i], packed[i + 1], packed[i + 2], packed[i + 3]) = (row.X, row.Y, row.Z, at);
                i += 4;
            }
        }

        return packed;
    }

    public static MultiMeshInstance3D Batch(string name, Mesh mesh, List<Transform3D> transforms, bool shadows) => Batch(name, mesh, Pack(transforms), shadows);

    private static MultiMeshInstance3D Batch(string name, Mesh mesh, float[] transforms, bool shadows)
    {
        var multiMesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = mesh, InstanceCount = transforms.Length / 12 };
        if (transforms.Length > 0)
        {
            multiMesh.Buffer = transforms;
        }

        return new MultiMeshInstance3D
        {
            Name = name,
            Multimesh = multiMesh,
            CastShadow = shadows ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off,
        };
    }

    /// <summary>Copie d'un modèle dont chaque matière est remplacée par le shader du décor (même couleur).</summary>
    private Mesh? PropMesh(string path)
    {
        if (_meshes.TryGetValue(path, out Mesh? known))
        {
            return known;
        }

        Mesh? mesh = HexGridView.LoadMesh(path)?.Duplicate() as Mesh;
        if (mesh is ArrayMesh array)
        {
            bool tree = !path.Contains("rock", System.StringComparison.Ordinal);
            for (int i = 0; i < array.GetSurfaceCount(); i++)
            {
                if (array.SurfaceGetMaterial(i) is { } source)
                {
                    array.SurfaceSetMaterial(i, Convert(source, tree));
                }
            }
        }
        else
        {
            Core.Log.Error("World", $"Modèle introuvable ou sans maillage : {path}");
        }

        _meshes[path] = mesh;
        return mesh;
    }

    private ShaderMaterial Convert(Material source, bool tree)
    {
        if (_converted.TryGetValue(source, out ShaderMaterial? done))
        {
            return done;
        }

        ShaderMaterial material = NewMaterial("world_prop");
        if (source is BaseMaterial3D plain)
        {
            material.SetShaderParameter("tint", plain.AlbedoColor);
            material.SetShaderParameter("surface_roughness", plain.Roughness);
            material.SetShaderParameter("surface_metallic", plain.Metallic);
            material.SetShaderParameter("glow", plain.EmissionEnabled ? plain.Emission : Colors.Black);
            material.SetShaderParameter("glow_energy", plain.EmissionEnabled ? plain.EmissionEnergyMultiplier : 0f);
        }

        material.SetShaderParameter("sway", tree ? 0.012f : 0f);
        _converted[source] = material;
        return material;
    }

    /// <summary>L'eau reflète ce qu'on voit à l'écran (plus finement selon la finesse choisie), et le ciel ailleurs.</summary>
    public void Reflect(GraphicsQuality quality, Color sky, bool rich)
    {
        _waterMaterial.SetShaderParameter("rich", rich);
        _waterMaterial.SetShaderParameter("reflect_steps", quality switch { GraphicsQuality.Light => 0, GraphicsQuality.Balanced => 14, _ => 28 });
        _waterMaterial.SetShaderParameter("sky_color", sky);
    }

    private ShaderMaterial NewMaterial(string shader)
    {
        var material = new ShaderMaterial { Shader = GD.Load<Shader>($"res://Assets/Shaders/{shader}.gdshader") };
        _grid.RegisterFog(material);
        return material;
    }

    /// <summary>Touffe d'herbe : sept brins fins en éventail (une vingtaine de sommets).</summary>
    public static ArrayMesh BuildTuft()
    {
        var vertices = new List<Vector3>();
        for (int i = 0; i < 7; i++)
        {
            float angle = i / 7f * Mathf.Tau + (i % 2) * 0.4f;
            var outward = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            var side = new Vector3(-outward.Z, 0f, outward.X) * 0.035f;
            Vector3 foot = outward * (0.05f + 0.05f * (i % 3));
            Vector3 tip = foot + outward * (0.10f + 0.04f * (i % 3)) + Vector3.Up * (0.30f + 0.07f * ((i * 3) % 4));
            vertices.AddRange(new[] { foot - side, tip, foot + side });
        }

        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = vertices.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = Enumerable.Repeat(Vector3.Up, vertices.Count).ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    /// <summary>Nappes de brume superposées au-dessus des terres inconnues.</summary>
    private Node3D BuildMist()
    {
        var root = new Node3D { Name = "Mist" };
        ShaderMaterial material = NewMaterial("world_mist");
        foreach (float height in new[] { 1.2f, 2.6f, 4.2f, 6f, 8f })
        {
            root.AddChild(new MeshInstance3D
            {
                Mesh = new PlaneMesh { Size = new Vector2(260f, 260f) },
                Position = new Vector3(0f, height, 0f),
                MaterialOverride = material,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            });
        }

        return root;
    }
}
