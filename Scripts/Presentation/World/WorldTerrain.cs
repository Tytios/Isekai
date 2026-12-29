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
    private readonly ShaderMaterial _groundMaterial;
    private readonly ShaderMaterial _waterMaterial;
    private readonly ShaderMaterial _grassMaterial;
    private readonly Dictionary<Material, ShaderMaterial> _converted = new();
    private readonly Dictionary<string, Mesh?> _meshes = new();
    private readonly Dictionary<HexCoord, List<(Vec2 Center, float Radius)>> _trunks = new();
    private readonly Node3D _mist;
    private readonly Mesh _tuft;

    /// <param name="grid">Grille qui affiche ce paysage (et fournit le brouillard).</param>
    /// <param name="relief">Relief du monde.</param>
    /// <param name="keepClear">Dalles sans arbre ni rocher (village, camp).</param>
    /// <param name="floor">Plancher du centre de formation : l'herbe ne le traverse pas.</param>
    public WorldTerrain(HexGridView grid, TerrainRelief relief, System.Func<HexCoord, bool> keepClear, Rect2 floor)
    {
        _grid = grid;
        _relief = relief;
        _keepClear = keepClear;
        _floor = floor;
        _groundMaterial = NewMaterial("world_ground");
        _waterMaterial = NewMaterial("world_water");
        _grassMaterial = NewMaterial("world_prop");
        _grassMaterial.SetShaderParameter("tint", GrassTint);
        _grassMaterial.SetShaderParameter("sway", 0.16f);
        _grassMaterial.SetShaderParameter("ground_lit", true);
        _tuft = BuildTuft();
        _mist = BuildMist();
        grid.AddChild(_mist);
    }

    public TerrainRelief Relief => _relief;

    public float HeightAt(Vec2 point) => _relief.HeightAt(point);

    /// <summary>Sol sous la surface de l'eau : on ne s'y tient pas.</summary>
    public bool IsUnderWater(Vec2 point) => _relief.HeightAt(point) < TerrainRelief.WaterLevel + 0.1f;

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
        internal (Vector3[] Vertices, Vector3[] Normals, Color[] Colors) Ground;
        internal Vector3[] Water = System.Array.Empty<Vector3>();
        internal readonly Dictionary<string, float[]> Props = new();
        internal float[] Grass = System.Array.Empty<float>();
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
        int minQ = cells.Min(c => c.Q), maxQ = cells.Max(c => c.Q), minR = cells.Min(c => c.R), maxR = cells.Max(c => c.R);
        return () =>
        {
            var draft = new Draft { Ground = ShapeGround(minQ, maxQ, minR, maxR) };
            ScatterDecor(draft, land);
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
        parent.AddChild(new MeshInstance3D { Name = "Ground", Mesh = MeshOf(draft.Ground.Vertices, draft.Ground.Normals, draft.Ground.Colors), MaterialOverride = _groundMaterial });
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

        if (draft.Grass.Length > 0)
        {
            MultiMeshInstance3D field = Batch("Grass", _tuft, draft.Grass, shadows: false);
            field.MaterialOverride = _grassMaterial;
            parent.AddChild(field);
        }

        if (draft.Water.Length > 0)
        {
            Mesh water = MeshOf(draft.Water, Enumerable.Repeat(Vector3.Up, draft.Water.Length).ToArray());
            parent.AddChild(new MeshInstance3D { Name = "Water", Mesh = water, MaterialOverride = _waterMaterial, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        }
    }

    private static ArrayMesh MeshOf(Vector3[] vertices, Vector3[] normals, Color[]? colors = null)
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = vertices;
        arrays[(int)Mesh.ArrayType.Normal] = normals;
        if (colors is not null)
        {
            arrays[(int)Mesh.ArrayType.Color] = colors;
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

    private (Vector3[] Vertices, Vector3[] Normals, Color[] Colors) ShapeGround(int minQ, int maxQ, int minR, int maxR)
    {
        // Le chunk est un losange en coordonnées axiales : une grille régulière dans ce repère se
        // raccorde exactement avec celle des chunks voisins (mêmes points, même relief).
        int columns = (maxQ - minQ + 1) * Divisions;
        int rows = (maxR - minR + 1) * Divisions;
        var points = new Vector3[columns + 1, rows + 1];
        var colors = new Color[columns + 1, rows + 1];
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
            }
        }

        int count = columns * rows * 6;
        var vertices = new Vector3[count];
        var normals = new Vector3[count];
        var tints = new Color[count];
        int i = 0;
        void Triangle(int ax, int ay, int bx, int by, int cx, int cy)
        {
            Vector3 a = points[ax, ay], b = points[bx, by], c = points[cx, cy];
            Vector3 normal = (c - a).Cross(b - a).Normalized();
            // Les pentes raides montrent la terre et la roche.
            float steep = Mathf.Clamp((0.86f - normal.Y) * 4f, 0f, 0.85f);
            foreach ((Vector3 p, Color tint) in new[] { (a, colors[ax, ay]), (b, colors[bx, by]), (c, colors[cx, cy]) })
            {
                vertices[i] = p;
                normals[i] = normal;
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

        return (vertices, normals, tints);
    }

    private static Color GroundColor(GroundSample ground, float random, Vec2 at)
    {
        // Prairie : du vert mousse à l'herbe sèche, par grandes nappes.
        float dry = (float)ProceduralTerrain.Noise(at.X / 23.0, at.Y / 23.0, 4242);
        Color color = Meadow.Lerp(DryMeadow, Mathf.SmoothStep(0.35f, 0.85f, dry));
        color = color.Lerp(ForestFloor, Mathf.SmoothStep(0.25f, 0.75f, ground.Forest) * 0.9f);
        color = color.Lerp(Stone, Mathf.SmoothStep(0.35f, 0.9f, ground.Rock) * (0.35f + 0.4f * random));
        color = color.Lerp(DryMeadow.Lerp(Stone, 0.35f), Mathf.SmoothStep(0.5f, 1f, ground.Hill) * 0.6f);
        color = color.Lerp(Dirt, ground.Road * (0.8f + 0.2f * random));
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

    private void ScatterDecor(Draft draft, IReadOnlyList<(HexCoord Cell, HexCell Content, bool Clear)> land)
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
                        if (_relief.IsCleared(at) || ground.Water > 0.18f || ground.Road > 0.15f || trunks.Any(t => Vec2.Distance(t.Center, at) < gap))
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
                if (ground.Water > 0.2f || ground.Road > 0.1f || _floor.HasPoint(new Vector2(at.X, at.Y)) || ProceduralTerrain.Noise(at.X / 4.0, at.Y / 4.0, 616) < 0.42)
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
    public void Reflect(GraphicsQuality quality, Color sky)
    {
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
