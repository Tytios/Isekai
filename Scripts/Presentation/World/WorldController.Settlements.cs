using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.Town;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Saves;
using Isekai.Simulation.Town;

namespace Isekai.Presentation.World;

/// <summary>
/// Les villages du monde. Chacun a ses bâtiments, ses habitants, son tableau, son étal et sa mémoire ; le
/// rang et les quêtes en cours, eux, appartiennent à la guilde, la même partout.
/// </summary>
/// <remarks>
/// Tout le code du village parle de « celui d'ici » (<see cref="_here"/>) : le plus proche du héros. On en
/// change en route, loin de tout (<see cref="LookAround"/>), jamais pendant une visite. Un nouveau village
/// est donc une ressource (<see cref="VillageResource"/>) et une scène, sans nouveau code.
/// </remarks>
public partial class WorldController
{
    /// <summary>Les villages de la zone ; le premier est celui du départ.</summary>
    [ExportGroup("Village")]
    [Export]
    public Godot.Collections.Array<VillageResource> Villages { get; set; } = new();

    private readonly List<Settlement> _settlements = new();

    /// <summary>Le village le plus proche (<c>null</c> : la zone n'en a pas).</summary>
    private Settlement? _here;

    private sealed class Settlement
    {
        public required VillageResource Data { get; init; }

        public required int Index { get; init; }

        public HexCoord Cell => new(Data.Cell.X, Data.Cell.Y);

        /// <summary>Ses dalles, sur la terre ferme (gardées : la capitale en compte près de trois cents).</summary>
        public List<HexCoord>? Cells { get; set; }

        public HamletView? Hamlet { get; set; }

        public GuildHallView? Hall { get; set; }

        /// <summary>Sa taverne (aucune s'il n'en a pas).</summary>
        public TavernView? Tavern { get; set; }

        /// <summary>Ses maisons où l'on entre.</summary>
        public List<HouseView> Houses { get; } = new();

        /// <summary>La salle du dépeceur, au fond du hall.</summary>
        public HouseView? Knackery { get; set; }

        /// <summary>L'infirmerie de la guilde, au fond du hall.</summary>
        public HouseView? Infirmary { get; set; }

        /// <summary>Une chambre de l'auberge, en haut de l'escalier.</summary>
        public HouseView? InnRoom { get; set; }

        public Label3D? Label { get; set; }

        public List<Villager> Villagers { get; } = new();

        public QuestBoard Board { get; set; } = new();

        public Market Market { get; set; } = new();

        public MerchantStore Store { get; } = new();

        /// <summary>On sait où il est : il figure sur la carte.</summary>
        public bool Known { get; set; }

        /// <summary>Le héros y est déjà entré, un jour.</summary>
        public bool Visited { get; set; }

        public bool Welcomed { get; set; }

        public bool TavernSeen { get; set; }

        /// <summary>Comment on y voit le héros (<see cref="Simulation.Town.Standing"/>).</summary>
        public int Standing { get; set; }

        public int DiceDay { get; set; } = -1;

        public int DiceGames { get; set; }

        /// <summary>Ses chantiers (vide : il n'en a pas).</summary>
        public VillageWorks Works { get; set; } = new(System.Array.Empty<WorkPlan>());

        /// <summary>Services demandés par ses habitants.</summary>
        public Favours Favours { get; set; } = new(System.Array.Empty<FavourPlan>());

        /// <summary>Ce que le héros a fait à sa dernière fête.</summary>
        public FestivalSave Festival { get; set; } = new();
    }

    // Raccourcis vers le village d'ici.
    private VillageResource? Village => _here?.Data;

    private HexCoord VillageCell => _here?.Cell ?? HexCoord.Zero;

    /// <summary>
    /// Où poser le héros sur cette dalle : son centre, sauf si la ville y a bâti un mur ou une fontaine (on se
    /// retrouve alors devant sa guilde).
    /// </summary>
    private Vector3 StandingSpot(HexCoord cell)
    {
        Vector3 center = Grid.CellToWorld(cell);
        return _settlements.FirstOrDefault(s => s.Data.IsRemote && s.Hamlet?.Holds(center) == true) is { Hamlet: { } city } && !city.IsClear(center)
            ? city.PlacePosition("hall_door", 0)
            : center;
    }

    /// <summary>Le hameau, posé dans le monde pour toute la partie.</summary>
    private HamletView? Hamlet => _here?.Hamlet;

    private GuildHallView? Hall => _here?.Hall;

    private TavernView? Tavern => _here?.Tavern;

    private QuestBoard Board => _here?.Board ?? _noBoard;

    private Market Market => _here?.Market ?? _noMarket;

    private MerchantStore Store => _here?.Store ?? _noStore;

    private List<Villager> Villagers => _here?.Villagers ?? _nobody;

    private readonly QuestBoard _noBoard = new();
    private readonly Market _noMarket = new();
    private readonly MerchantStore _noStore = new();
    private readonly List<Villager> _nobody = new();

    /// <summary>Avant tout le reste : le terrain a besoin de savoir où sont les villages.</summary>
    private void SetUpSettlements()
    {
        foreach (VillageResource data in Villages)
        {
            _settlements.Add(new Settlement { Data = data, Index = _settlements.Count, Known = _settlements.Count == 0, Visited = _settlements.Count == 0, Standing = data.StartingStanding });
        }

        _here = _settlements.FirstOrDefault();
        foreach (Settlement settlement in _settlements)
        {
            settlement.Market = NewMarket(settlement, null);
            settlement.Works = new VillageWorks(settlement.Data.Works.Select(w => w.ToPlan()));
            settlement.Favours = new Favours(settlement.Data.Favours.Select(f => f.ToPlan()));
        }
    }

    /// <summary>Le marché d'un village : sa réserve habituelle, ce qu'il vend à l'étal, et ses prix à lui.</summary>
    private static Market NewMarket(Settlement settlement, IReadOnlyDictionary<string, double>? surplus)
    {
        VillageResource data = settlement.Data;
        Dictionary<string, double> normal = data.Reserve.ToDictionary(kv => kv.Key, kv => (double)kv.Value);
        foreach (ItemResource item in data.Stock)
        {
            normal[item.Id] = System.Math.Max(normal.GetValueOrDefault(item.Id), item.DailyStock);
        }

        foreach (WeaponResource weapon in data.WeaponStock)
        {
            normal[WeaponGood(weapon.Id)] = 1;
        }

        return new Market(surplus, data.LocalPrices.ToDictionary(kv => kv.Key, kv => (double)kv.Value), normal);
    }

    /// <summary>Une arme sur un étal : ses identifiants pourraient se confondre avec ceux des objets.</summary>
    private static string WeaponGood(string weaponId) => $"w:{weaponId}";

    /// <summary>Fait ceci pour chaque village, comme si le héros y était.</summary>
    private void InEachVillage(System.Action<Settlement> action)
    {
        Settlement? here = _here;
        foreach (Settlement settlement in _settlements)
        {
            _here = settlement;
            action(settlement);
        }

        _here = here;
    }

    /// <summary>Le héros s'est déplacé : le village d'ici est le plus proche.</summary>
    private void LookAround()
    {
        WatchTheCity();
        if (InHamlet || Indoors || _settlements.MinBy(s => s.Cell.DistanceTo(_heroCell)) is not { } nearest || nearest == _here)
        {
            return;
        }

        GoLiveIn(nearest);
        Log.Info(LogCategory, $"Village le plus proche : {nearest.Data.Name}.");
    }

    /// <summary>Le village d'ici est désormais celui-là.</summary>
    private void GoLiveIn(Settlement nearest)
    {
        HideVillagers();
        _here = nearest;
        TickVillageLife();
        // Pendant notre absence, chacun a suivi sa journée : on les retrouve à leur place.
        foreach (Villager villager in Villagers)
        {
            PutInPlace(villager);
        }

        RefreshVillagersVisibility();
    }

    /// <summary>On sait désormais où est ce village : le voile s'en écarte, il est sur la carte.</summary>
    private void Discover(Settlement settlement)
    {
        settlement.Known = true;
        _fog.AddAlwaysVisible(CellsOf(settlement));
    }

    private IEnumerable<HexCoord> CellsOf(Settlement settlement) => settlement.Cells ??= HexCoord.Range(settlement.Cell, settlement.Data.SafeRadius).Where(IsLand).ToList();

    /// <summary>Tuiles en plus de son rayon d'où l'on aperçoit une grande ville.</summary>
    private const int CitySight = 7;

    /// <summary>
    /// La grande ville : ses toits se voient de loin, bien avant ses portes, et on ne la dessine que d'assez près.
    /// </summary>
    private void WatchTheCity()
    {
        foreach (Settlement city in _settlements)
        {
            if (city.Hamlet is null)
            {
                continue;
            }

            city.Hamlet.ShowVeil(city.Known || (InHamlet && city == _here) ? null : Grid.Veil);
            if (!city.Data.IsRemote)
            {
                // Sol pas encore chargé : ses maisons flotteraient.
                city.Hamlet.Visible = _map.Contains(city.Cell) || (InHamlet && city == _here);
                continue;
            }

            if (_here is null)
            {
                continue;
            }

            int away = _heroCell.DistanceTo(city.Cell) - city.Data.SafeRadius;
            city.Hamlet.Visible = away <= CitySight + 6 || InHamlet;
            if (!city.Known && away <= CitySight)
            {
                Discover(city);
                RefreshFog(force: true);
            }
        }
    }

    /// <summary>Le village où une quête est affichée : celui des données, ou celui qu'un ennui du monde regarde.</summary>
    private Settlement? OwnerOf(string questId) => _settlements.FirstOrDefault(s => s.Data.Quests.Any(q => q.Id == questId))
        ?? _settlements.FirstOrDefault(s => s.Data.Id == _guild.Quests.FirstOrDefault(q => q.Id == questId)?.Village)
        ?? _settlements.FirstOrDefault();

    private QuestResource? QuestSource(string questId) => _settlements.SelectMany(s => s.Data.Quests).FirstOrDefault(q => q.Id == questId);

    /// <summary>Un village visité occupe-t-il ce point ?</summary>
    private bool InAnyHamlet(Vector3 point) => _settlements.Any(s => s.Hamlet?.Holds(point) == true);

    // ───────────────────────────── Sauvegarde ─────────────────────────────

    private Dictionary<string, VillageSave> CaptureVillages() => _settlements.ToDictionary(s => s.Data.Id, s => new VillageSave
    {
        Known = s.Known,
        Visited = s.Visited,
        Standing = s.Standing,
        Market = s.Market.Surplus.ToDictionary(kv => kv.Key, kv => kv.Value),
        Board = s.Board.Capture(),
        DiceDay = s.DiceDay,
        DiceGames = s.DiceGames,
        Works = s.Works.Capture(),
        Festival = s.Festival,
        Favours = s.Favours.Capture(),
    });

    private void LoadVillages(SaveGame save)
    {
        foreach (Settlement settlement in _settlements)
        {
            bool first = settlement.Index == 0;
            if (!save.World.Villages.TryGetValue(settlement.Data.Id, out VillageSave? state))
            {
                // Ancienne sauvegarde : un seul village, dont l'état était rangé avec celui du monde.
                state = first ? new VillageSave { Known = true, Visited = true, Standing = settlement.Data.StartingStanding, Market = save.World.Market, Board = save.Guild.Board } : new VillageSave { Standing = settlement.Data.StartingStanding };
            }

            settlement.Standing = state.Standing;
            settlement.Visited = state.Visited;
            settlement.Market = NewMarket(settlement, state.Market);
            settlement.Board = new QuestBoard(state.Board);
            settlement.DiceDay = state.DiceDay;
            settlement.DiceGames = state.DiceGames;
            settlement.Works = new VillageWorks(settlement.Data.Works.Select(w => w.ToPlan()), state.Works);
            settlement.Festival = state.Festival ?? new FestivalSave();
            settlement.Favours = new Favours(settlement.Data.Favours.Select(f => f.ToPlan()), state.Favours);
            if (state.Known && !first)
            {
                Discover(settlement);
            }
        }
    }
}
