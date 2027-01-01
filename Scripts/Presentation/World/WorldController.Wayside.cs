using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Presentation.UI;
using Isekai.Simulation.Hex;
using Isekai.Simulation.World;
using Vec2 = System.Numerics.Vector2;

namespace Isekai.Presentation.World;

/// <summary>
/// Ce qui donne envie d'aller voir (notes de conception §5.6, d'après Zelda: Breath of the Wild). Chaque lieu a son signe,
/// plus haut que les arbres, et sa lueur la nuit : on les voit avant de l'avoir trouvé, sans nom ni marque sur la carte.
/// Une butte cache l'entrée jusqu'au dernier moment. D'un grand repère, où l'on monte, on voit loin.
/// </summary>
public partial class WorldController
{
    private const string WaysideModels = "res://Assets/Models/Generated/wayside/";

    /// <summary>Une sorte de signe.</summary>
    /// <param name="Model">Son modèle.</param>
    /// <param name="Foot">Rayon où l'on bute.</param>
    /// <param name="Clear">Rayon où aucun arbre ne pousse.</param>
    /// <param name="Range">D'aussi loin, on le voit : plus le lieu compte, plus il porte.</param>
    /// <param name="Glow">Sa lueur, la nuit. Jamais le bleu d'éveil.</param>
    private sealed record SignKind(string Model, float Foot, float Clear, float Range, Color Glow);

    private static readonly SignKind DungeonSign = new("sign_dungeon", 1.9f, 5f, 340f, new(1f, 0.26f, 0.10f));
    private static readonly SignKind FallenSign = new("sign_fallen", 3.2f, 5f, 320f, new(0.55f, 1f, 0.62f));
    private static readonly SignKind RuinSign = new("sign_ruin", 3.1f, 6.5f, 280f, new(0.66f, 0.42f, 1f));
    private static readonly SignKind SeamSign = new("sign_seam", 4.4f, 8f, 240f, new(1f, 0.46f, 0.55f));
    private static readonly SignKind GroveSign = new("sign_grove", 1.3f, 8f, 240f, new(0.78f, 1f, 0.25f));
    private static readonly SignKind PassageSign = new("sign_passage", 3.3f, 5f, 240f, new(0.92f, 0.95f, 1f));
    private static readonly Color ShrineGlow = new(1f, 0.78f, 0.36f);
    private static readonly Dictionary<string, SignKind> ShrineSigns = new()
    {
        ["road"] = new("sign_road", 0.8f, 2.4f, 200f, ShrineGlow),
        ["roots"] = new("sign_roots", 1.9f, 3.6f, 200f, ShrineGlow),
        ["lake"] = new("sign_lake", 0.8f, 3f, 200f, ShrineGlow),
        ["stone"] = new("sign_stone", 2.2f, 3f, 200f, ShrineGlow),
        ["wind"] = new("sign_wind", 0.8f, 3f, 200f, ShrineGlow),
    };

    /// <summary>Ce qui pousse ou affleure autour d'un gisement et d'un verger : de quoi remplir un sac, et une pièce rare pour plus tard.</summary>
    private static readonly string[] SeamNodes = { "iron_vein", "hill_vein", "iron_vein", "moonstone_vein" };
    private static readonly string[] GroveNodes = { "goyavier", "vital_herb", "vacoa", "wild_letchi" };

    /// <summary>Un passage de moins de tant de dalles ne fait gagner aucun temps.</summary>
    private const int ShortestPassage = 14;

    private const float PassageReach = 4.6f;

    /// <summary>Les pieds des signes : une scène de voyage ne s'installe pas contre.</summary>
    private readonly List<(Vector2 Center, float Radius)> _signFeet = new();

    private bool AgainstSign(HexCoord cell) => Flat2(Grid.CellToWorld(cell)) is var at && _signFeet.Any(f => f.Center.DistanceTo(at) < f.Radius + EncounterFootprint + 3f);

    /// <summary>Un lieu vu de loin : où il est, et le haut de son signe.</summary>
    private sealed record WaySign(string Kind, HexCoord Cell, Vector3 Top, float Range);

    private readonly List<WaySign> _signs = new();
    private readonly List<(string Kind, HexCoord Cell, Node3D View)> _bounties = new();
    private readonly Dictionary<HexCoord, string> _richCells = new();
    private readonly Dictionary<HexCoord, HexCoord> _passages = new();
    private readonly List<(StandardMaterial3D Material, Color Color)> _glows = new();
    private readonly List<HexCoord> _freedSites = new();
    private float _glowLit = -1f;

    /// <summary>Le lieu le plus proche d'où l'on peut arriver : le départ ou un village.</summary>
    private Vec2 ArrivalTo(Vec2 place) => _settlements.Select(s => Grid.Layout.HexToWorld(s.Cell)).Append(Grid.Layout.HexToWorld(HexCoord.Zero)).OrderBy(p => Vec2.Distance(p, place)).First(p => Vec2.Distance(p, place) > 30f);

    /// <summary>
    /// À poser en tout dernier : les lieux d'une partie commencée gardent leur place. Les autels en trop ont laissé la leur
    /// à des gisements, des vergers et des passages.
    /// </summary>
    private void RaiseWayside(IReadOnlyCollection<HexCoord> avoid)
    {
        FillFreedSites();
        foreach (DungeonSite site in _dungeonSites)
        {
            SignNear(DungeonSign, site.Cell, site.At, GateFootprint);
        }

        foreach (HexCoord ruin in _ruins)
        {
            SignNear(RuinSign, ruin, Grid.CellToWorld(ruin), 4f);
        }

        foreach (Settlement village in _settlements)
        {
            Vector3 center = Grid.CellToWorld(village.Cell);
            if (village.Data.IsFallen)
            {
                SignNear(FallenSign, village.Cell, center, Simulation.Town.VillagePlan.Of(village.Data.Layout).Edge);
            }
            else
            {
                Smoke(village, center);
            }
        }

        foreach (Shrine shrine in _shrines.Where(s => ShrineSigns.ContainsKey(s.Data.Id)))
        {
            SignNear(ShrineSigns[shrine.Data.Id], shrine.Cell, shrine.View.GlobalPosition, 1.5f);
        }

        foreach (Shrine spire in _shrines.Where(s => s.Data.IsTemple))
        {
            _signs.Add(new WaySign("spire", spire.Cell, TopOf(spire.View), 260f));
        }

        _signs.AddRange(_landmarks.Select(l => new WaySign("landmark", l.Cell, TopOf(l.View), 380f)));
        RaiseMounds(avoid);
        foreach (HexCoord cell in _signs.Select(s => Grid.WorldToCell(s.Top with { Y = 0f })).Where(_map.Contains).DistinctBy(c => ChunkCoord.Of(c, ChunkSize)))
        {
            RebuildChunkOf(cell);
        }

        Log.Info(LogCategory, $"Signes : {string.Join(", ", _signs.GroupBy(s => s.Kind).Select(g => $"{g.Key} {g.Count()}"))} ; {Grid.Terrain!.Relief.Mounds.Count} buttes ; {_passages.Count / 2} raccourcis ; somme {_signs.Sum(s => s.Top.X + (s.Top.Z * 3f)):0.00}.");
    }

    private void FillFreedSites()
    {
        // Ce que le terrain dit : contre des rochers, un gisement ; contre des arbres, un verger ; au bord d'un chemin, un passage.
        bool Suits(HexCoord c, ShrineGround ground) => Shrines.Suits(c, ground, _world.CellAt, OnAnyRoad);
        bool Fits(HexCoord c, SignKind kind) => Grid.FootingAt(Grid.CellToWorld(c), kind.Foot, 0f) is { IsDry: true, Drop: < 1.3f }
            && Enumerable.Range(0, 12).All(i => !Grid.Terrain!.Relief.IsOnRoad(At(c) + (new Vec2(Mathf.Cos(i / 12f * Mathf.Tau), Mathf.Sin(i / 12f * Mathf.Tau)) * kind.Clear)));
        List<HexCoord> left = _freedSites.ToList();
        List<HexCoord> Take(SignKind kind, ShrineGround ground, int most)
        {
            List<HexCoord> cells = Wayside.Thin(left.Where(c => Suits(c, ground) && Fits(c, kind)).ToList(), most).Kept.ToList();
            left.RemoveAll(cells.Contains);
            return cells;
        }

        foreach ((HexCoord a, HexCoord b) in Wayside.Pair(Take(PassageSign, ShrineGround.Roadside, 4), ShortestPassage))
        {
            (_passages[a], _passages[b]) = (b, a);
            Bounty(PassageSign, a);
            Bounty(PassageSign, b);
        }

        foreach ((SignKind kind, ShrineGround ground, string[] nodes) in new[] { (SeamSign, ShrineGround.Rocks, SeamNodes), (GroveSign, ShrineGround.Forest, GroveNodes) })
        {
            foreach (HexCoord cell in Take(kind, ground, 4))
            {
                Bounty(kind, cell);
                foreach ((HexCoord near, string node) in cell.Neighbors().Where(n => IsLand(n) && !OnAnyRoad(n) && !InVillage(n) && !_ruins.Contains(n) && _dungeonSites.All(d => d.Cell != n)).Zip(nodes))
                {
                    _richCells[near] = node;
                }
            }
        }

        Vec2 At(HexCoord c) => Grid.Layout.HexToWorld(c);
    }

    private void Bounty(SignKind kind, HexCoord cell)
    {
        Vector3 at = Grid.SetDown(Grid.CellToWorld(cell), kind.Foot, 0f);
        // L'ouverture regarde le chemin.
        Vector3 facing = cell.Neighbors().Where(OnAnyRoad).Aggregate(Vector3.Zero, (sum, n) => sum + Grid.CellToWorld(n) - Grid.CellToWorld(cell));
        float yaw = facing.Length() < 1f ? ProceduralTerrain.Hash(cell.Q, cell.R, 59) % 360 * Mathf.Pi / 180f : Mathf.Atan2(facing.X, facing.Z);
        _bounties.Add((kind.Model, cell, PutSign(kind, cell, at, yaw)));
    }

    /// <summary>Dresse un signe derrière un lieu, vu d'où l'on arrive ; à défaut, tout autour.</summary>
    private void SignNear(SignKind kind, HexCoord cell, Vector3 place, float girth)
    {
        var center = new Vec2(place.X, place.Z);
        Vec2 away = center - ArrivalTo(center);
        float behind = Mathf.Atan2(away.Y, away.X);
        List<(Vector2 Center, float Radius)> solids = Solids().Where(s => s.Center.DistanceTo(new Vector2(center.X, center.Y)) < s.Radius + girth + 24f).ToList();
        foreach (float extra in new[] { 1f, 3f, 5.5f, 9f })
        {
            for (int step = 0; step < 24; step++)
            {
                float angle = behind + ((step + 1) / 2 * (step % 2 == 0 ? -1 : 1) * Mathf.Tau / 24f), far = girth + kind.Foot + extra;
                Vector3 at = place + new Vector3(Mathf.Cos(angle) * far, 0f, Mathf.Sin(angle) * far);
                var flat = new Vec2(at.X, at.Z);
                if (Grid.FootingAt(at, kind.Foot, 0f) is { IsDry: true, Drop: < 1f } && !Grid.Terrain!.Relief.IsCleared(flat)
                    && solids.All(s => s.Center.DistanceTo(new Vector2(flat.X, flat.Y)) > s.Radius + kind.Foot + 0.5f)
                    && Enumerable.Range(0, 12).All(i => !Grid.Terrain.Relief.IsOnRoad(flat + (new Vec2(Mathf.Cos(i / 12f * Mathf.Tau), Mathf.Sin(i / 12f * Mathf.Tau)) * (kind.Foot + 0.6f)))))
                {
                    PutSign(kind, cell, Grid.SetDown(at, kind.Foot, 0f), Mathf.Pi - behind + Mathf.Pi / 2f);
                    return;
                }
            }
        }

        Log.Warning(LogCategory, $"Pas de place pour {kind.Model} près de {cell}.");
    }

    private Node3D PutSign(SignKind kind, HexCoord cell, Vector3 at, float yaw)
    {
        Node3D view = GD.Load<PackedScene>($"{WaysideModels}{kind.Model}.glb").Instantiate<Node3D>();
        view.Name = $"{kind.Model}_{_signs.Count}";
        Grid.AddChild(view);
        view.Rotation = new Vector3(0f, yaw, 0f);
        view.GlobalPosition = at;
        foreach (GeometryInstance3D part in view.FindChildren("*", nameof(GeometryInstance3D), true, false).OfType<GeometryInstance3D>())
        {
            part.VisibilityRangeEnd = kind.Range;
        }

        Grid.Tower(view);
        var foot = new Vector2(at.X, at.Z);
        _obstacles.Add((foot, kind.Foot));
        _signFeet.Add((foot, kind.Foot));
        _rubble.Add((foot, kind.Clear));
        Vector3 top = TopOf(view);
        _signs.Add(new WaySign(kind.Model, cell, top, kind.Range));
        Glow(view, top, kind.Glow, 4.5f, kind.Range);
        return view;
    }

    /// <summary>Le plus haut point d'un modèle posé, dans le monde.</summary>
    private static Vector3 TopOf(Node3D view)
        => view.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>()
            .SelectMany(m => m.Mesh.GetFaces().Select(v => m.GlobalTransform * v)).MaxBy(v => v.Y);

    /// <summary>La lueur d'un lieu, la nuit : un halo à sa cime. Une seule matière par couleur, réglée une fois pour toutes les lueurs.</summary>
    private void Glow(Node3D view, Vector3 top, Color color, float size, float range)
    {
        int known = _glows.FindIndex(g => g.Color == color);
        if (known < 0)
        {
            StandardMaterial3D made = Atmosphere.GlowMaterial(color, 1f);
            made.BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled;
            made.DisableFog = true;
            // Un cœur de braise et un large halo : un disque plein ressemblait à une lanterne géante.
            ((GradientTexture2D)made.AlbedoTexture).Gradient = new Gradient { Colors = new[] { Colors.White, new Color(1f, 1f, 1f, 0.55f), new Color(1f, 1f, 1f, 0.10f), new Color(1f, 1f, 1f, 0f) }, Offsets = new[] { 0f, 0.07f, 0.30f, 1f } };
            _glows.Add((made, color));
            known = _glows.Count - 1;
        }

        var halo = new MeshInstance3D { Name = "Glow", Mesh = new QuadMesh { Size = Vector2.One * size, Material = _glows[known].Material }, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = range };
        halo.AddToGroup("wayside_glow");
        view.AddChild(halo);
        halo.GlobalPosition = top - (Vector3.Up * 0.6f);
    }

    /// <summary>Les lueurs montent avec l'obscurité, comme les lampes.</summary>
    private void TickGlows()
    {
        float lit = _combat is null ? Mathf.SmoothStep(0.15f, 0.8f, _atmosphere.Darkness) : 0f;
        if (Mathf.Abs(lit - _glowLit) < 0.01f)
        {
            return;
        }

        _glowLit = lit;
        foreach ((StandardMaterial3D material, Color color) in _glows)
        {
            material.AlbedoColor = (color * (1.3f * lit)) with { A = lit };
        }

        GetTree().CallGroup("wayside_glow", Node3D.MethodName.SetVisible, lit > 0.02f);
    }

    /// <summary>Un village vit : sa fumée monte au-dessus des bois, et la nuit, on devine ses feux.</summary>
    private void Smoke(Settlement village, Vector3 center)
    {
        int fires = village.Data.IsRemote ? 3 : 1;
        for (int i = 0; i < fires; i++)
        {
            float angle = (i * Mathf.Tau / 3f) + 0.7f, far = fires > 1 ? 22f : 3f;
            var fire = new Node3D { Name = $"Smoke_{village.Data.Id}_{i}" };
            Grid.AddChild(fire);
            fire.GlobalPosition = center + new Vector3(Mathf.Cos(angle) * far, 8f, Mathf.Sin(angle) * far);
            var soft = new Gradient { Colors = new[] { Colors.White, new Color(1f, 1f, 1f, 0f) }, Offsets = new[] { 0f, 1f } };
            fire.AddChild(new CpuParticles3D
            {
                Amount = 26,
                Lifetime = 17,
                Preprocess = 17,
                EmissionShape = CpuParticles3D.EmissionShapeEnum.Sphere,
                EmissionSphereRadius = 0.5f,
                Direction = new Vector3(0.14f, 1f, 0.05f),
                Spread = 4f,
                Gravity = new Vector3(0.05f, 0f, 0.02f),
                InitialVelocityMin = 1.9f,
                InitialVelocityMax = 2.3f,
                ScaleAmountMin = 0.8f,
                ScaleAmountMax = 1.2f,
                ScaleAmountCurve = Line((0f, 0.35f), (1f, 1f)),
                ColorRamp = new Gradient { Colors = new[] { new Color(0.80f, 0.82f, 0.86f, 0f), new Color(0.80f, 0.82f, 0.86f, 0.75f), new Color(0.88f, 0.90f, 0.94f, 0f) }, Offsets = new[] { 0f, 0.14f, 1f } },
                Mesh = new QuadMesh
                {
                    Size = Vector2.One * 6.5f,
                    Material = new StandardMaterial3D
                    {
                        ShadingMode = BaseMaterial3D.ShadingModeEnum.PerVertex,
                        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                        VertexColorUseAsAlbedo = true,
                        BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles,
                        BillboardKeepScale = true,
                        DisableReceiveShadows = true,
                        AlbedoTexture = new GradientTexture2D { Gradient = soft, Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(0.5f, 0f), Width = 64, Height = 64 },
                    },
                },
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                VisibilityRangeEnd = 380f,
            });
            Glow(fire, fire.GlobalPosition + (Vector3.Up * 2f), new Color(1f, 0.60f, 0.24f), 11f, 380f);
        }

        _signs.Add(new WaySign("smoke", village.Cell, center + (Vector3.Up * 30f), 380f));

        static Curve Line((float X, float Y) from, (float X, float Y) to)
        {
            var curve = new Curve();
            curve.AddPoint(new Vector2(from.X, from.Y));
            curve.AddPoint(new Vector2(to.X, to.Y));
            return curve;
        }
    }

    // ───────────────────────────── Cacher, puis dévoiler ─────────────────────────────

    /// <summary>
    /// Une butte devant l'entrée des lieux qui comptent, là où rien ne les cachait déjà. Posées après tout le reste : là où le
    /// sol bouge, il n'y a rien.
    /// </summary>
    private void RaiseMounds(IReadOnlyCollection<HexCoord> avoid)
    {
        TerrainRelief relief = Grid.Terrain!.Relief;
        List<(Vector2 Center, float Radius)> solids = Solids().ToList();
        var mounds = new List<Mound>();
        bool IsFree(Vec2 top)
        {
            HexCoord cell = Grid.Layout.WorldToHex(top);
            return avoid.All(a => a.DistanceTo(cell) > 1) && _shrines.All(s => s.Cell.DistanceTo(cell) > 1) && !_richCells.ContainsKey(cell) && !InVillage(cell)
                && mounds.All(m => Vec2.Distance(m.Center, top) > m.Radius * 2f)
                && solids.All(s => s.Center.DistanceTo(new Vector2(top.X, top.Y)) > s.Radius + Wayside.MoundRadius + 1f)
                && Enumerable.Range(0, 24).Select(i => top + (new Vec2(Mathf.Cos(i / 12f * Mathf.Tau), Mathf.Sin(i / 12f * Mathf.Tau)) * (i < 12 ? Wayside.MoundRadius + 2f : 6f))).Append(top)
                    .All(p => !relief.IsOnRoad(p) && !relief.IsCleared(p) && relief.Sample(p).Water < 0.05f);
        }

        foreach (HexCoord place in _dungeonSites.Select(d => d.Cell).Concat(_ruins).Concat(_bounties.Select(b => b.Cell)))
        {
            Vec2 at = Grid.Layout.HexToWorld(place), from = ArrivalTo(at);
            Vec2 ahead = at + (Vec2.Normalize(from - at) * 18f);
            // Un bois ou une colline sur le chemin fait déjà l'affaire.
            if (!_world.CellAt(Grid.Layout.WorldToHex(ahead)).BlocksSight && Wayside.Screen(at, from, IsFree) is { } mound)
            {
                mounds.Add(mound);
            }
        }

        foreach (HexCoord cell in mounds.Select(m => Grid.Layout.WorldToHex(m.Center)))
        {
            _world.RaiseHill(cell);
            _reliefChanged(cell);
        }

        relief.Mounds = mounds;
        foreach (HexCoord cell in mounds.SelectMany(m => HexCoord.Range(Grid.Layout.WorldToHex(m.Center), 2)).Where(_map.Contains).DistinctBy(c => ChunkCoord.Of(c, ChunkSize)))
        {
            RebuildChunkOf(cell);
        }

        // Une partie d'avant les signes : le héros dormait peut-être là où l'un d'eux se dresse.
        _heroView.SnapTo(Grid.OnGround(PushOut(_heroView.GlobalPosition)));
    }

    /// <summary>Oublie ce que le relief avait retenu d'une dalle.</summary>
    private System.Action<HexCoord> _reliefChanged = _ => { };

    // ───────────────────────────── Voir loin ─────────────────────────────

    /// <summary>Dalles vues d'ordinaire, d'une colline, et d'un grand repère.</summary>
    private const int HillSight = 5, PerchSight = 10;

    /// <summary>Le grand repère où le héros est monté.</summary>
    private Node3D? _perch;

    private bool Perched => _perch is not null;

    /// <summary>
    /// Ce qu'on voit d'ici : d'une colline, par-dessus les arbres ; d'un grand repère, tout le pays — sauf les lieux eux-mêmes,
    /// qui font un trou dans la vue. On sait où aller, pas ce qu'on y trouvera.
    /// </summary>
    private bool LookFromHere() => Perched
        ? _fog.Update(_heroCell, PerchSight, above: true, hidden: SecretCells())
        : _world.CellAt(_heroCell).Feature == HexFeature.Hill ? _fog.Update(_heroCell, System.Math.Max(HillSight, VisionRadius), above: true) : _fog.Update(_heroCell, VisionRadius);

    private HashSet<HexCoord> SecretCells() => _dungeonSites.Select(d => d.Cell).Concat(_ruins).Concat(_bounties.Select(b => b.Cell)).Concat(_shrines.Select(s => s.Cell))
        .Concat(_settlements.Where(s => !s.Known).SelectMany(CellsOf)).Where(c => !_fog.Explored.Contains(c)).ToHashSet();

    private Offer? PerchOffer(Vector3 hero)
    {
        if (Perched)
        {
            return new Offer("descendre", () => _ = ThroughTheDoor(ClimbDown), ContourKind.Use) { Word = "Descendre" };
        }

        if (_riding || _landmarks.FirstOrDefault(l => NearFoot(l, hero)) is not { View: { } view } || _monsters.Any(m => m.Awareness.Alerted && m.View.Visible))
        {
            return null;
        }

        return new Offer("monter", () => _ = ThroughTheDoor(() => ClimbUp(view)), ContourKind.Use, _heroView) { Word = "Monter" };
    }

    /// <summary>Contre un de ses pieds : une arche en a deux, un cercle de pierres en a huit.</summary>
    private bool NearFoot((HexCoord Cell, Node3D View) mark, Vector3 hero) => _landmarkFeet[mark.View].Any(f => f.Center.DistanceTo(Flat2(hero)) < f.Radius + 2f);

    private void ClimbUp(Node3D view)
    {
        StopWalking();
        _perch = view;
        _groundSpot = _heroView.GlobalPosition;
        _heroView.SnapTo(view.GlobalPosition);
        // « SnapTo » repose au sol : ici, c'est le sommet qu'on veut.
        _heroView.GlobalPosition = TopOf(view);
        CameraRig.SnapTo(_heroView.GlobalPosition);
        CameraRig.ZoomTo(14f);
        RefreshFog(force: true);
        SaveNow();
    }

    private Vector3 _groundSpot;

    private void ClimbDown()
    {
        _perch = null;
        _heroView.SnapTo(Grid.OnGround(_groundSpot));
        CameraRig.SnapTo(_heroView.GlobalPosition);
        CameraRig.ZoomTo(ExplorationZoom);
        RefreshFog(force: true);
    }

    // ───────────────────────────── Raccourcis ─────────────────────────────

    private Vector3 MouthOf(HexCoord cell)
    {
        Node3D view = _bounties.First(b => b.Cell == cell).View;
        return Grid.OnGround(view.GlobalPosition + (view.Basis * new Vector3(0f, 0f, 4.2f)));
    }

    private Offer? PassageOffer(Vector3 hero)
    {
        foreach ((HexCoord cell, HexCoord twin) in _passages)
        {
            Vector3 mouth = MouthOf(cell);
            if (Flat2(mouth - hero).Length() < PassageReach - 2f)
            {
                return new Offer("se faufiler", () => _ = ThroughTheDoor(() => Emerge(twin)), ContourKind.Use, _bounties.First(b => b.Cell == cell).View) { Word = "Se faufiler" };
            }
        }

        return null;
    }

    private void Emerge(HexCoord cell)
    {
        StopWalking();
        Vector3 mouth = MouthOf(cell);
        _heroCell = Grid.WorldToCell(mouth);
        RefreshChunks();
        _heroView.SnapTo(Grid.OnGround(PushOut(mouth)));
        Vector3 out_ = mouth - _bounties.First(b => b.Cell == cell).View.GlobalPosition;
        _heroView.FaceTowards(mouth + out_);
        CameraRig.RestoreYaw(Mathf.Atan2(-out_.X, -out_.Z));
        CameraRig.SnapTo(_heroView.GlobalPosition);
        RefreshFog(force: true);
        SaveNow();
    }

    // ───────────────────────────── Carte, mesures, contrôles ─────────────────────────────

    /// <summary>Sur la carte une fois vus, sans un mot.</summary>
    private IEnumerable<(HexCoord Cell, MapSign Sign)> BountiesOnMap() => _bounties.Where(b => _fog.Explored.Contains(b.Cell))
        .Select(b => (b.Cell, b.Kind == SeamSign.Model ? MapSign.Seam : b.Kind == GroveSign.Model ? MapSign.Grove : MapSign.Passage));

    /// <summary>Hauteur de ce qui cache la vue en un point : le sol, et les bois dessus.</summary>
    private float CoverAt(Vec2 at)
    {
        GroundSample ground = Grid.Terrain!.Relief.Sample(at);
        return ground.Height + (ground.Forest > 0.55f ? 13f : 0f);
    }

    /// <summary>
    /// De chaque lieu, combien d'autres appellent ? L'œil est à la hauteur de la caméra. C'est la mesure de tout le reste :
    /// aucun, on ne sait plus où aller ; trop, plus rien ne ressort.
    /// </summary>
    private List<(WaySign From, int Seen)> CountSights()
        => _signs.Select(from =>
        {
            // Du lieu même ; s'il est au fond d'un bois, en en faisant le tour.
            int here = SeenFrom(from.Cell);
            return (from, here > 0 ? here : HexCoord.Range(from.Cell, 2).Where(IsLand).Select(SeenFrom).DefaultIfEmpty(0).Max());

            int SeenFrom(HexCoord cell)
            {
                Vec2 at = Grid.Layout.HexToWorld(cell);
                float eye = Grid.Terrain!.Relief.HeightAt(at) + 4f;
                return _signs.Count(to => to.Cell != from.Cell && Vec2.Distance(at, new Vec2(to.Top.X, to.Top.Z)) < to.Range && Wayside.Sees(at, eye, new Vec2(to.Top.X, to.Top.Z), to.Top.Y - 2f, CoverAt));
            }
        }).ToList();

    private void ProbeWayside()
    {
        List<(WaySign From, int Seen)> sights = CountSights();
        foreach (IGrouping<string, (WaySign From, int Seen)> kind in sights.GroupBy(s => s.From.Kind))
        {
            GD.Print($"VUE {kind.Key} : {string.Join(" ", kind.Select(k => $"{k.From.Cell}={k.Seen}"))}");
        }

        GD.Print($"VUE moyenne {sights.Average(s => s.Seen):0.0}, lieux {_signs.Select(s => s.Cell).Distinct().Count()}, buttes {Grid.Terrain!.Relief.Mounds.Count}");
        // Un seul peut se perdre au fond des bois ; deux, et l'on tourne en rond.
        Probe(sights.Count(s => s.Seen == 0) <= 1, $"de ces lieux, on n'en voit aucun autre : {string.Join(", ", sights.Where(s => s.Seen == 0).Select(s => $"{s.From.Kind} {s.From.Cell}"))}");
        Probe(sights.Average(s => s.Seen) is >= 2 and <= 9, $"en moyenne, {sights.Average(s => s.Seen):0.0} lieux visibles depuis chaque lieu");
        Probe(_dungeonSites.All(d => _signs.Any(s => s.Cell == d.Cell)) && _ruins.All(r => _signs.Any(s => s.Cell == r)), "un donjon ou une ruine n'a pas de signe");
        Probe(_bounties.Count >= 6 && _passages.Count >= 2, $"{_bounties.Count} gisements, vergers et passages");
        Probe(_bounties.Count(b => b.Kind != PassageSign.Model) == 0 || _richCells.Count >= 6, "les gisements sont vides");

        HexCoord home = _heroCell;
        (HexCoord a, HexCoord b) = _passages.First();
        Emerge(b);
        Probe(_heroCell.DistanceTo(b) <= 1 && CanStandAt(_heroView.GlobalPosition) && PassageOffer(_heroView.GlobalPosition) is not null, "on ne ressort pas du passage");
        Emerge(a);
        Probe(_heroCell.DistanceTo(a) <= 1 && CanStandAt(_heroView.GlobalPosition), "le passage ne ramène pas");

        StandOn(_landmarks[0].Cell);
        int known = _fog.Explored.Count;
        List<HexCoord> secrets = SecretCells().Where(c => c.DistanceTo(_heroCell) <= PerchSight && _map.Contains(c)).ToList();
        ClimbUp(_landmarks[0].View);
        Probe(_heroView.GlobalPosition.Y > 9f && _fog.Explored.Count > known + 60 && FindOffer()?.Word == "Descendre", "monter ne montre rien, ou l'on ne redescend pas");
        Probe(secrets.All(c => !_fog.Explored.Contains(c)), "d'en haut, un lieu se dévoile sans qu'on y aille");
        ClimbDown();
        Probe(_heroView.GlobalPosition.Y < 12f && !Perched, "on reste en haut");
        StandOn(home);
    }

    /// <summary>Développement, « --show=sign:sign_dungeon:0:60 » : devant le premier signe de cette sorte, à soixante mètres ; « --show=perch:0 » : en haut du repère 0.</summary>
    private async System.Threading.Tasks.Task ShowSign(string[] parts)
    {
        if (parts[1] == "mouth")
        {
            // « --show=sign:mouth » : devant l'ouverture d'un passage, en la regardant.
            Emerge(_passages.First().Value);
            Vector3 hole = _bounties.First(b => b.Cell == _passages.First().Value).View.GlobalPosition;
            Vector3 back = _heroView.GlobalPosition + ((_heroView.GlobalPosition - hole).Normalized() * 2f);
            _heroView.SnapTo(Grid.OnGround(back));
            CameraRig.RestoreYaw(Mathf.Atan2(back.X - hole.X, back.Z - hole.Z));
            CameraRig.SnapTo(_heroView.GlobalPosition);
            return;
        }

        WaySign sign = _signs.Where(s => s.Kind == parts[1]).ElementAt(int.Parse(parts[2], System.Globalization.CultureInfo.InvariantCulture));
        float away = parts.Length > 3 ? parts[3].ToFloat() : 40f;
        Vec2 place = new(sign.Top.X, sign.Top.Z);
        // Un endroit dégagé d'où l'on voit le signe, à peu près à cette distance.
        Vec2 at = HexCoord.Range(sign.Cell, (int)(away / 10f) + 2).Where(c => _world.CellAt(c) is { IsWalkable: true, Feature: HexFeature.None } && !InVillage(c)).Select(c => Grid.Layout.HexToWorld(c))
            .Where(p => !Grid.Terrain!.Relief.IsCleared(p)).OrderBy(p => Wayside.Sees(p, Grid.Terrain!.Relief.HeightAt(p) + 4f, place, sign.Top.Y - 5f, CoverAt) ? 0 : 1).ThenBy(p => Mathf.Abs(Vec2.Distance(p, place) - away)).First();
        _heroCell = Grid.Layout.WorldToHex(at);
        RefreshChunks();
        _heroView.SnapTo(Grid.OnGround(PushOut(new Vector3(at.X, 0f, at.Y))));
        RefreshFog(force: true);
        Vector3 to = sign.Top - _heroView.GlobalPosition;
        CameraRig.RestoreYaw(Mathf.Atan2(-to.X, -to.Z));
        CameraRig.SnapTo(_heroView.GlobalPosition);
        CameraRig.ZoomTo(7f);
        // Pour la photo : les bêtes s'effacent.
        foreach (WorldMonster beast in _monsters.ToList())
        {
            beast.View.QueueFree();
            _monsters.Remove(beast);
        }

        await Frames(4);
        CameraRig.Gaze(-4f);
    }
}
