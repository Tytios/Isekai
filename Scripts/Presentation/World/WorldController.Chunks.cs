using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Data;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.World;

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

        Grid.BuildStreaming(_map, (ChunkLoadRadius * 2 + 1) * ChunkSize, new TerrainRelief(CellAt, Grid.Layout, Seed, Roads(), VillageGrounds()), c => c == _camp || c.DistanceTo(HexCoord.Zero) <= 1 || VillageCells().Contains(c) || _dungeonSites.Any(d => d.Cell == c) || _landmarks.Any(l => l.Cell == c) || _shrines.Any(s => s.Cell == c) || (_encounterView is not null && c == _encounterCell) || _traces.ContainsKey(c), TrainingFloor(), SanctuaryFloors());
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
            roads.Add(new(At(from), At(settlement.Cell), settlement.Data.IsRemote ? 2.1f : 1.7f, 1f, settlement.Data.IsRemote ? Simulation.Town.VillagePlan.Of(settlement.Data.Layout).Edge + PavedApproach : 0f));
            from = settlement.Cell;
        }

        // Les vieux chemins, à demi effacés, mènent aux villages morts.
        roads.AddRange(_settlements.Where(s => s.Data.IsFallen).Select(s => new RoadTrack(At(RoadOrigin(s)), At(s.Cell), 1.4f, 0.3f)));
        return roads;
    }

    /// <summary>La capitale a de quoi paver ses abords : autant de mètres devant sa porte.</summary>
    private const float PavedApproach = 170f;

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

            MonsterResource data = LocalOf(lair.Cell) ?? locals[lair.Species % locals.Count];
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
