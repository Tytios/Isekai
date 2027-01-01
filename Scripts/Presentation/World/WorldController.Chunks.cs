using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.World;

using Vec2 = System.Numerics.Vector2;

namespace Isekai.Presentation.World;

/// <summary>
/// Monde en chunks (§5) et monstres vétérans : chargement des chunks autour du héros, repaires
/// générés au-delà de la zone faite à la main, niveaux et titres gagnés en tuant.
/// </summary>
public partial class WorldController
{
    /// <summary>Côté d'un chunk, en dalles.</summary>
    [ExportGroup("Monde")]
    [Export(PropertyHint.Range, "4,32")]
    public int ChunkSize { get; set; } = 10;

    /// <summary>Chunks chargés autour de celui du héros (1 : bloc de 3 × 3).</summary>
    [Export(PropertyHint.Range, "1,3")]
    public int ChunkLoadRadius { get; set; } = 1;

    /// <summary>Zones périlleuses, sur la route de la capitale.</summary>
    [Export]
    public Godot.Collections.Array<PerilZoneResource> Perils { get; set; } = new();

    private ChunkedWorld _world = null!;
    private ChunkCoord? _heroChunk;
    private string _chunkKey = string.Empty;
    private readonly List<MonsterResource> _wildSpecies = new();

    private const int RegionRadius = 11;
    private const int RegionShare = 60;

    /// <summary>Niveaux en plus des repaires générés (éloignement), par repaire.</summary>
    private readonly Dictionary<HexCoord, int> _lairBonus = new();

    private Veterans _veterans = new();

    private void SetUpChunks()
    {
        _world = new ChunkedWorld(Seed, WorldRadius, ChunkSize, ChunkLoadRadius, VillageClearings().Append(HexCoord.Zero).Append(_camp), Causeway(), Perils.Select(p => p.ToZone()).ToList());
        _map = _world.Map;
        // Plusieurs chunks se calculent en même temps : la mémoire des dalles doit le supporter.
        var cells = new System.Collections.Concurrent.ConcurrentDictionary<HexCoord, HexCell>();
        HexCell CellAt(HexCoord c)
        {
            // Le relief relit souvent les mêmes dalles : on garde leur contenu.
            if (!cells.TryGetValue(c, out HexCell cell))
            {
                cells[c] = cell = _world.CellAt(c);
            }

            return cell;
        }

        _reliefChanged = c => cells.TryRemove(c, out _);
        Grid.BuildStreaming(_map, (ChunkLoadRadius * 2 + 1) * ChunkSize, new TerrainRelief(CellAt, Grid.Layout, Seed, Roads(), VillageGrounds()), c => c == _camp || c.DistanceTo(HexCoord.Zero) <= 1 || VillageCells().Contains(c) || _dungeonSites.Any(d => d.Cell == c) || _landmarks.Any(l => l.Cell == c) || _shrines.Any(s => s.Cell == c) || _bounties.Any(b => b.Cell == c) || (_encounterView is not null && c == _encounterCell) || _traces.ContainsKey(c), TrainingFloor(), SanctuaryFloors(), () => Solids().Select(s => (new System.Numerics.Vector2(s.Center.X, s.Center.Y), s.Radius)));
        _wildSpecies.AddRange(Species.Except(Outlaws).Where(m => m.Visual is not null && m.Region.Length == 0 && m != Catalog.Rival?.Beast).OrderBy(m => m.Id, System.StringComparer.Ordinal));
    }

    /// <summary>Chemins : une sente jusqu'au camp, la grand-route de village en village, pavée aux abords de la capitale, et de vieux chemins ailleurs.</summary>
    private List<RoadTrack> Roads()
    {
        System.Numerics.Vector2 At(HexCoord cell) => Grid.Layout.HexToWorld(cell);
        var roads = new List<RoadTrack> { new(At(HexCoord.Zero), At(_camp), 1.1f, 0.6f) };
        // Du départ au premier village, puis de village en village.
        HexCoord from = HexCoord.Zero;
        foreach (Settlement settlement in _settlements.Where(s => !s.Data.IsFallen))
        {
            // Plus on approche de la capitale, plus il passe de monde.
            roads.Add(new(At(from), At(settlement.Cell), settlement.Data.IsRemote ? 2.1f : 1.7f, 1f, settlement.Data.IsRemote ? Simulation.Town.VillagePlan.Of(settlement.Data.Layout).Edge + PavedApproach : 0f, Skip: Behind(from)));
            from = settlement.Cell;
        }

        // Les vieux chemins, à demi effacés, mènent aux villages morts.
        roads.AddRange(_settlements.Where(s => s.Data.IsFallen).Select(s => new RoadTrack(At(RoadOrigin(s)), At(s.Cell), 1.4f, 0.3f, Skip: Behind(RoadOrigin(s)))));
        if (roads.FindIndex(CrossesHall) is >= 0 and var i)
        {
            roads[i] = roads[i] with { Skip = HallSkip };
            roads.AddRange(AroundHall(roads[i]));
        }

        foreach (RoadTrack road in roads.Where(r => r.Skip > 0f && r.Skip != HallSkip).ToList())
        {
            roads.AddRange(Detour(road));
        }

        // Là où tout se rejoint, la terre est à nu : sans ce rond, chaque chemin finissait pour lui, bout contre bout.
        roads.Add(new(At(HexCoord.Zero), At(HexCoord.Zero) + new Vec2(0f, 0.4f), 2.5f, IsDetail: true));
        return roads;
    }

    /// <summary>Écart entre le mur d'un village et le chemin qui en fait le tour.</summary>
    private const float Bypass = 11f;

    /// <summary>Aux deux bouts, le détour s'écarte d'autant pour rejoindre la route en biseau plutôt qu'à angle droit.</summary>
    private const float Merge = 13f;

    /// <summary>Un point du tour d'un village, à la fraction <paramref name="t"/> du trajet, vu de son centre.</summary>
    private static Vec2 AroundWall(float gate, float turn, float t, float ring)
    {
        float angle = gate + (turn * t);
        // Le biseau prend une trentaine de degrés à chaque bout.
        float end = Mathf.Clamp(1f - (Mathf.Min(t, 1f - t) * Mathf.Abs(turn) / 0.55f), 0f, 1f);
        return new Vec2(Mathf.Sin(angle), Mathf.Cos(angle)) * (ring + (Merge * end * end));
    }

    /// <summary>Au départ, la vieille route vers le nord traversait la halle de formation.</summary>
    private const float HallSkip = 34f;

    /// <summary>Longueur cachée d'un chemin qui part de cette dalle : dans un village, il en sortait par le mur du fond.</summary>
    private float Behind(HexCoord origin)
        => _settlements.FirstOrDefault(s => s.Cell == origin) is { } town ? Simulation.Town.VillagePlan.Of(town.Data.Layout).Radius + Bypass + Merge : 0f;

    /// <summary>La vieille route passe-t-elle dans la halle de Hilda ?</summary>
    private bool CrossesHall(RoadTrack road)
    {
        Vec2 start = Grid.Layout.HexToWorld(HexCoord.Zero);
        return road.From == start && Vec2.Distance(road.Nearest(start + new Vec2(HallOffset.X, HallOffset.Z), out _), start + new Vec2(HallOffset.X, HallOffset.Z)) < 7f;
    }

    /// <summary>Elle quitte la sente du camp, passe derrière les mannequins, et longe la halle.</summary>
    private IEnumerable<RoadTrack> AroundHall(RoadTrack road)
    {
        Vec2 start = road.From;
        var points = new List<Vec2> { start + new Vec2(-7.5f, 4.3f), start + new Vec2(-10.4f, 1f), start + new Vec2(-12f, -5f), start + new Vec2(-12.3f, -14f), start + new Vec2(-11.6f, -24f), start + (Vec2.Normalize(road.To - start) * HallSkip) };
        return points.Zip(points.Skip(1), (a, b) => new RoadTrack(a, b, road.HalfWidth, 0.6f, IsDetail: true));
    }

    /// <summary>Du portail au chemin, en longeant le mur du village par le plus court côté : par là passent aussi les carrioles.</summary>
    private IEnumerable<RoadTrack> Detour(RoadTrack road)
    {
        Settlement town = _settlements.MinBy(s => Vec2.Distance(Grid.Layout.HexToWorld(s.Cell), road.From))!;
        float gate = YawOf(town);
        Vec2 way = road.To - road.From;
        float turn = Mathf.Wrap(Mathf.Atan2(way.X, way.Y) - gate, -Mathf.Pi, Mathf.Pi);
        int steps = Mathf.Max(1, Mathf.CeilToInt(Mathf.Abs(turn) * road.Skip / 7f));
        Vec2 On(int i) => road.From + AroundWall(gate, turn, (float)i / steps, road.Skip - Merge);
        return Enumerable.Range(0, steps).Select(i => new RoadTrack(On(i), On(i + 1), road.HalfWidth, Mathf.Max(road.Wear, 0.5f), IsDetail: true));
    }

    /// <summary>La capitale a de quoi paver ses abords : autant de mètres devant sa porte.</summary>
    private const float PavedApproach = 170f;

    /// <summary>Combien de récoltes et de repaires de chaque sorte, par anneau de 100 m : pour régler leur répartition.</summary>
    private void TakeCensus()
    {
        int[] rings = { 0, 6, 12, 20, 30, 45, 65 };
        string Row(string name, IEnumerable<HexCoord> cells) => $"{name,-22}" + string.Concat(rings.Zip(rings.Skip(1), (a, b) => $"{cells.Count(c => c.DistanceTo(HexCoord.Zero) >= a && c.DistanceTo(HexCoord.Zero) < b),6}"));
        List<HexCoord> land = HexCoord.Range(HexCoord.Zero, rings[^1]).Where(IsLand).ToList();
        List<Simulation.Town.GatherNode> nodes = Catalog.Gathering.Select(n => n.ToNode()).ToList();
        var growing = land.Select(c => (Cell: c, Node: Simulation.Town.Gathering.NodeAt(c, _world.CellAt, nodes, Seed))).Where(s => s.Node is not null).ToList();
        GD.Print($"{"anneau (dalles)",-22}" + string.Concat(rings.Skip(1).Select(r => $"{"<" + r,6}")));
        GD.Print(Row("terre", land));
        foreach (GatherNodeResource node in Catalog.Gathering.OrderBy(n => n.MinLevel).ThenBy(n => n.Id))
        {
            GD.Print(Row($"{node.MinLevel} {node.Id}", growing.Where(g => g.Node!.Id == node.Id).Select(g => g.Cell)));
        }

        var lairs = Spawns.Where(s => s.Monster is not null).Select(s => (Cell: new HexCoord(s.Cell.X, s.Cell.Y), Data: s.Monster!, Bonus: 0))
            .Concat(land.Select(c => ChunkCoord.Of(c, ChunkSize)).Distinct().SelectMany(WildLairs)).ToList();
        foreach (var kin in lairs.GroupBy(l => l.Data).OrderBy(k => k.Key.Level).Where(k => k.Key.Level <= 8))
        {
            GD.Print(Row($"b{kin.Key.Level} {kin.Key.Id}", kin.Select(l => l.Cell)));
        }
    }

    /// <summary>Le sol vu de haut, pour contrôler les tracés d'un coup d'œil sans ouvrir de fenêtre.</summary>
    private void DrawRoadmap(string[] wanted)
    {
        const int size = 900;
        (float x, float z, float side) = (wanted[0].ToFloat(), wanted[1].ToFloat(), wanted[2].ToFloat());
        Image image = Image.CreateEmpty(size, size, false, Image.Format.Rgb8);
        for (int i = 0; i < size; i++)
        {
            for (int j = 0; j < size; j++)
            {
                GroundSample ground = Grid.Terrain!.Relief.Sample(new Vec2(x + (((i / (float)size) - 0.5f) * side), z + (((j / (float)size) - 0.5f) * side)));
                Color color = new Color(0.36f, 0.50f, 0.25f).Lerp(new Color(0.12f, 0.30f, 0.14f), ground.Forest).Lerp(new Color(0.5f, 0.5f, 0.52f), ground.Rock).Lerp(new Color(0.45f, 0.42f, 0.2f), ground.Hill * 0.6f);
                color = color.Lerp(ground.Paved > 0.3f ? new Color(0.75f, 0.74f, 0.72f) : new Color(0.86f, 0.70f, 0.44f), Mathf.Clamp(ground.Road, 0f, 1f));
                image.SetPixel(i, j, ground.Water > 0.35f ? new Color(0.2f, 0.4f, 0.7f) : color);
            }
        }

        void Dot(Vector3 at, Color color)
        {
            var spot = new Vector2I((int)(((at.X - x) / side + 0.5f) * size), (int)(((at.Z - z) / side + 0.5f) * size));
            image.FillRect(new Rect2I(spot - (Vector2I.One * 5), Vector2I.One * 10).Intersection(new Rect2I(0, 0, size, size)), color);
        }

        Dot(_campfire.GlobalPosition, Colors.OrangeRed);
        if (_instructor is not null)
        {
            Dot(_instructor.GlobalPosition, Colors.Magenta);
        }

        foreach (Vector3 at in _dungeonSites.Select(d => d.At).Concat(_shrines.Select(s => Grid.CellToWorld(s.Cell))).Concat(_landmarks.Select(l => Grid.CellToWorld(l.Cell))))
        {
            if (Grid.Terrain!.Relief.Sample(new Vec2(at.X, at.Z)).Road > 0.1f)
            {
                Log.Warning(LogCategory, $"Un chemin passe sur un lieu : {at}.");
            }
        }

        foreach (Vector3 at in _dungeonSites.Select(d => d.At).Concat(_shrines.Select(s => Grid.CellToWorld(s.Cell))))
        {
            Dot(at, Colors.Black);
        }

        image.SavePng(wanted[3]);
        Log.Info(LogCategory, $"Plan des chemins : {wanted[3]}, villages {string.Join(" ", _settlements.Select(s => s.Label?.GlobalPosition.ToString() ?? "?"))}.");
    }

    /// <summary>Les pavés de la route, devant la capitale : de vraies pierres, par lots d'une trentaine de mètres.</summary>
    private void PaveRoads()
    {
        foreach (RoadTrack road in Roads().Where(r => r.Paved > 0f))
        {
            Settlement city = _settlements.MinBy(s => System.Numerics.Vector2.Distance(Grid.Layout.HexToWorld(s.Cell), road.To))!;
            Simulation.Town.VillagePlan plan = Simulation.Town.VillagePlan.Of(city.Data.Layout);
            System.Numerics.Vector2 center = road.To;
            Grid.AddPaving(road.Pave(Grid.Terrain!.Relief, plan.PaverSize, Seed + 61, at => System.Numerics.Vector2.Distance(at, center) < plan.Edge + 1f));
        }
    }

    /// <summary>
    /// Les dalles de la grand-route, du dernier village à la capitale, et celles des chemins vers les villages morts : elle traverse des coins dangereux, mais on
    /// peut toujours la suivre à pied sec.
    /// </summary>
    private IEnumerable<HexCoord> Causeway()
        => _settlements.Where(s => (s.Data.IsRemote && s.Index > 0) || s.Data.IsFallen).SelectMany(s =>
        {
            System.Numerics.Vector2 a = Grid.Layout.HexToWorld(RoadOrigin(s)), b = Grid.Layout.HexToWorld(s.Cell);
            int steps = RoadOrigin(s).DistanceTo(s.Cell) * 3;
            return Enumerable.Range(0, steps + 1).Select(i => Grid.Layout.WorldToHex(System.Numerics.Vector2.Lerp(a, b, (float)i / steps)));
        }).Distinct();

    /// <summary>Les ruines et leurs débris (on marche dedans : ils n'arrêtent pas le héros, mais rien ne pousse au travers).</summary>
    private readonly List<(Vector2 Center, float Radius)> _rubble = new();

    /// <summary>
    /// Tout ce qui est posé dans le monde et que la nature ne doit pas traverser. La cour de Hilda compte des deux côtés : un
    /// jour, elle se retourne (retour de l'auteur, 01/01/2027).
    /// </summary>
    private IEnumerable<(Vector2 Center, float Radius)> Solids()
    {
        Vector3 start = Grid.CellToWorld(HexCoord.Zero);
        IEnumerable<(Vector2, float)> court = DummySpots.Append(InstructorSpot).Append(RackSpot).SelectMany(s => new[] { s, s with { X = -s.X } })
            .Select(s => (new Vector2(start.X + s.X, start.Z + s.Z), 2.4f));
        return _obstacles.Concat(_rubble).Concat(court).Concat(_dungeonSites.Select(d => (new Vector2(d.At.X, d.At.Z), GateFootprint)));
    }

    /// <summary>La place au sol d'un objet posé : son centre et un rayon qui le couvre.</summary>
    private static (Vector2 Center, float Radius) FootOf(Node3D thing)
    {
        Aabb box = thing.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>().Select(m => m.GlobalTransform * m.GetAabb()).Aggregate((a, b) => a.Merge(b));
        Vector3 center = box.GetCenter();
        return (new Vector2(center.X, center.Z), Mathf.Max(box.Size.X, box.Size.Z) / 2f);
    }

    /// <summary>Tout est posé : les arbres plantés trop tôt, au travers d'une ruine ou d'un lampadaire, sont replantés à côté.</summary>
    private void ClearOvergrowth()
    {
        foreach (HexCoord cell in Grid.Terrain!.Overgrown().Where(_map.Contains).DistinctBy(c => ChunkCoord.Of(c, ChunkSize)))
        {
            RebuildChunkOf(cell);
        }
    }

    /// <summary>Redessine le chunk d'une dalle (le camp vient de s'y installer : plus d'arbres).</summary>
    private void RebuildChunkOf(HexCoord cell)
    {
        var chunk = ChunkCoord.Of(cell, ChunkSize);
        Grid.RemoveChunk(ChunkName(chunk));
        Grid.AddChunk(ChunkName(chunk), chunk.Cells(ChunkSize));
    }

    /// <summary>Vrai si la dalle est de la terre ferme, même hors des chunks chargés.</summary>
    private bool IsLand(HexCoord cell) => _world.CellAt(cell).Terrain != HexTerrain.Water;

    /// <summary>
    /// Charge les chunks autour du héros et décharge les autres, avec leurs repaires générés. Ne
    /// fait rien tant que le héros reste dans le même chunk.
    /// </summary>
    /// <returns>Vrai si des chunks ont changé (le brouillard est alors à redessiner).</returns>
    /// <param name="force">Même si le héros n'a pas changé de chunk.</param>
    /// <param name="later">Au chargement : reçoit les chunks à planter, un par image, au lieu de les planter ici.</param>
    /// <param name="walking">En marchant : le paysage se calcule à côté et se pose un chunk par image (voir <see cref="TickPlanting"/>).</param>
    private bool RefreshChunks(bool force = false, List<ChunkCoord>? later = null, bool walking = false)
    {
        if (!walking)
        {
            FinishPlanting();
        }

        var chunk = ChunkCoord.Of(_heroCell, ChunkSize);
        // Partie à deux : l'hôte garde aussi chargés les chunks autour du héros de l'invité.
        List<HexCoord> centers = _parties.Where(p => p.RemotePeer is not null).Select(p => p.Cell).Prepend(_heroCell).ToList();
        string key = string.Join(";", centers.Select(c => ChunkCoord.Of(c, ChunkSize)));
        if (!force && _chunkKey == key)
        {
            return false;
        }

        bool heroMoved = _heroChunk != chunk;
        _heroChunk = chunk;
        _chunkKey = key;
        var (added, removed) = _world.Refresh(centers);
        foreach (ChunkCoord gone in removed)
        {
            Grid.RemoveChunk(ChunkName(gone));
            UprootChunk(gone);
            foreach (HexCoord lair in _activeLairs.Keys.Where(l => _lairBonus.ContainsKey(l) && ChunkCoord.Of(l, ChunkSize) == gone).ToList())
            {
                _activeLairs.Remove(lair);
            }

            // Les monstres partent avec leur chunk ; leur population, elle, continue de vivre.
            foreach (WorldMonster monster in _monsters.Where(m => !m.Busy && m.Herd is { } herd && ChunkCoord.Of(herd.Land.Cell, ChunkSize) == gone).ToList())
            {
                _monsters.Remove(monster);
                monster.View.QueueFree();
            }
        }

        if (later is not null)
        {
            later.AddRange(added);
        }
        else if (walking && Grid.Terrain is { } terrain)
        {
            _planting.RemoveAll(p => removed.Contains(p.Chunk));
            _planting.AddRange(added.Select(fresh => (fresh, System.Threading.Tasks.Task.Run(terrain.Plan(fresh.Cells(ChunkSize).Where(_map.Contains).ToList())))));
        }
        else
        {
            foreach (ChunkCoord fresh in added)
            {
                PlantChunk(fresh);
            }
        }

        if (!walking)
        {
            ShowHerds();
        }

        Core.Log.Info(LogCategory, $"Chunks : +{added.Count} −{removed.Count} autour du chunk ({chunk.X}, {chunk.Y}), {_monsters.Count} monstres.");
        if (!heroMoved && !force)
        {
            return added.Count > 0;
        }

        Grid.MoveFogWindow(new HexCoord((chunk.X - ChunkLoadRadius) * ChunkSize, (chunk.Y - ChunkLoadRadius) * ChunkSize));
        return true;
    }

    /// <summary>
    /// Chunks en cours de calcul. Ils sont à un chunk au moins du héros, dans la brume : on ne les voit pas arriver.
    /// Construits d'un bloc, ils arrêtaient l'image un dixième de seconde à chaque passage de limite.
    /// </summary>
    private readonly List<(ChunkCoord Chunk, System.Threading.Tasks.Task<WorldTerrain.Draft> Draft)> _planting = new();

    /// <summary>Les bêtes des nouveaux chunks arrivent une par une.</summary>
    private bool _herdsWaiting;

    /// <summary>Un seul pas par image : poser un chunk calculé, ou faire venir une bête.</summary>
    private void TickPlanting()
    {
        int ready = _planting.FindIndex(p => p.Draft.IsCompleted);
        if (ready >= 0)
        {
            (ChunkCoord chunk, System.Threading.Tasks.Task<WorldTerrain.Draft> draft) = _planting[ready];
            _planting.RemoveAt(ready);
            PlantChunk(chunk, draft.Result);
            _herdsWaiting = true;
        }
        else if (_planting.Count == 0 && _herdsWaiting)
        {
            _herdsWaiting = ShowHerds(most: 1) > 0;
        }
    }

    /// <summary>Le héros change de lieu, ou la suite a besoin de tout : on n'attend plus.</summary>
    private void FinishPlanting()
    {
        if (_planting.Count == 0)
        {
            return;
        }

        foreach ((ChunkCoord chunk, System.Threading.Tasks.Task<WorldTerrain.Draft> draft) in _planting)
        {
            PlantChunk(chunk, draft.Result);
        }

        _planting.Clear();
        _herdsWaiting = false;
        ShowHerds();
    }

    private void PlantChunk(ChunkCoord fresh, WorldTerrain.Draft? draft = null)
    {
        Grid.AddChunk(ChunkName(fresh), fresh.Cells(ChunkSize), draft);
        GrowChunk(fresh);
        MakeRoomForTrees(fresh);
        foreach ((HexCoord cell, MonsterResource data, int bonus) in WildLairs(fresh))
        {
            _lairBonus[cell] = bonus;
            _activeLairs[cell] = data;
        }

        SettleChunk(fresh);
    }

    /// <summary>Repaires sauvages d'un chunk, chargé ou non : toujours les mêmes pour une graine de monde.</summary>
    private List<(HexCoord Cell, MonsterResource Data, int Bonus)> WildLairs(ChunkCoord chunk)
    {
        var found = new List<(HexCoord Cell, MonsterResource Data, int Bonus)>();
        foreach (GeneratedLair lair in _world.LairsIn(chunk, _wildSpecies.Count))
        {
            // Les espèces redoutables ne vivent que loin du point de départ.
            int distance = lair.Cell.DistanceTo(HexCoord.Zero);
            List<MonsterResource> locals = _wildSpecies.Where(m => m.WildDistance <= distance).ToList();
            if (locals.Count == 0)
            {
                continue;
            }

            MonsterResource data = LocalOf(lair.Cell) ?? KindOf(lair.Cell, locals);
            found.Add((lair.Cell, data, lair.LevelBonus));
            MonsterResource companion = data.Companion as MonsterResource ?? data;
            // Toujours dans le même chunk : ils arrivent et repartent ensemble.
            found.AddRange(HexCoord.Range(lair.Cell, 1)
                .Where(c => c != lair.Cell && ChunkCoord.Of(c, ChunkSize) == chunk && IsLand(c) && found.All(f => f.Cell != c))
                .Take(data.CompanionCount)
                .Select(c => (c, companion, lair.LevelBonus))
                .ToList());
        }

        return found;
    }

    /// <summary>L'espèce d'un repaire, au prorata de ce que chacune occupe.</summary>
    private MonsterResource KindOf(HexCoord lair, List<MonsterResource> locals)
    {
        int pick = Draw.For(Seed, "kind", lair.Q, lair.R).Next(0, locals.Sum(m => m.WildShare));
        return locals.First(m => (pick -= m.WildShare) < 0);
    }

    /// <summary>Autour des villages à relever, plus de la moitié des repaires sont ceux des bêtes du coin (§9.3).</summary>
    private MonsterResource? LocalOf(HexCoord lair)
    {
        if (_settlements.FirstOrDefault(s => s.Data.IsFallen && s.Cell.DistanceTo(lair) <= RegionRadius) is not { } town)
        {
            return null;
        }

        List<MonsterResource> kin = Catalog.Monsters.Where(m => m.Region == town.Data.Id && !m.IsBoss).OrderBy(m => m.Id, System.StringComparer.Ordinal).ToList();
        SeededRandom dice = Draw.For(Seed, "region", lair.Q, lair.R);
        return kin.Count > 0 && dice.Next(0, 100) < RegionShare ? kin[dice.Next(0, kin.Count)] : null;
    }

    /// <summary>Toutes les espèces connues : le bestiaire du catalogue et celles placées à la main.</summary>
    private IEnumerable<MonsterResource> Species
        => Catalog.Monsters.Concat(Spawns.Select(s => s.Monster).OfType<MonsterResource>()).Concat(Outlaws).Concat(new[] { Catalog.Rival?.Beast }.OfType<MonsterResource>()).Distinct();

    /// <summary>Les bandits : des gens, donc sans territoire ni petits.</summary>
    private IEnumerable<MonsterResource> Outlaws
        => new[] { Catalog.Living?.Rookie, Catalog.Living?.Thug, Catalog.Living?.Archer, Catalog.Living?.Chief }.OfType<MonsterResource>();

    private static string ChunkName(ChunkCoord chunk) => $"Chunk_{chunk.X}_{chunk.Y}".Replace('-', 'm');
}
