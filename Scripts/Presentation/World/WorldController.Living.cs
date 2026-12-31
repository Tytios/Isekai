using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.UI;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Living;
using Isekai.Simulation.Network;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Town;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>
/// Le monde vivant (demande de l'auteur du 24/12/2026), tel qu'on le voit : les populations proches du héros
/// deviennent des monstres, les ennuis deviennent des papiers à la guilde. Tout ce qui se décide est dans
/// <see cref="LivingWorld"/> ; ce fichier ne fait que montrer, et rapporter ce que fait le héros.
/// </summary>
public partial class WorldController
{
    /// <summary>Chunks suivis autour du départ et de chaque village, chargés ou non.</summary>
    private const int RegionChunks = 2;

    /// <summary>Écart entre deux membres d'une même population : deux bêtes collées s'engagent ensemble.</summary>
    private const int HerdSpacing = 2;

    /// <summary>Taille d'un alpha, par rapport aux siens.</summary>
    private const float HerdAlphaScale = 1.18f;

    private LivingWorld? _living;
    private Simulation.Living.LivingSave? _livingSave;
    private double _nextLivingAt;
    private int _reviewedStep = -1;

    /// <summary>Armes reprises à des alphas : à rendre à la guilde, ou à garder.</summary>
    private readonly List<Spoil> _spoils = new();

    /// <summary>Quêtes que le monde a réglées sans le héros, à lui dire au comptoir.</summary>
    private readonly List<string> _lapsed = new();

    private int LivingStep => (int)System.Math.Floor(PlaySeconds / LivingWorld.StepSeconds);

    private double WorldDay => PlaySeconds / DayClock.DayLengthSeconds;

    // ───────────────────────────── Mise en place ─────────────────────────────

    /// <summary>Le monde reprend là où il en était, et rattrape l'absence du joueur.</summary>
    private async Task WakeWorld()
    {
        if (IsGuest || Catalog.Living is not { } data)
        {
            return;
        }

        _living?.Depths.Capture().ForEach(d => _dungeonStates[d.Id] = d);
        List<Good> goods = _itemsById.Values.Where(i => i.Price > 0 || i.BuyPrice > 0).Select(i => ToGood(i, data)).ToList();
        goods.AddRange(_weaponsById.Values.Where(w => w.BuyPrice > 0).Select(w => new Good(WeaponGood(w.Id), w.Name, w.BuyPrice, Gear: true)));
        _living = new LivingWorld(Seed, data.ToRules(), _veterans, _settlements.Select(ToTownship), goods, data.Peddlers.Select(p => p.ToPeddler()).ToList(), _livingSave)
        {
            RoadLength = (from, to) => LengthOf(RoadBetween(from, to)),
            AreNeighbours = AreNeighbours,
            Hideout = FindHideout,
            OnMap = name => _parties.Any(p => p.Data.Name == name),
            LootOf = LootOf,
            // Une arme de maître ne se perd pas chez les gobelins : seulement celles qu'on voit chez les marchands.
            Weapons = _weaponsById.Values.Where(w => w.BuyPrice > 0 && w.Look?.Model is not null).OrderBy(w => w.Id, System.StringComparer.Ordinal).Select(w => w.Id).ToList(),
            IsNear = herd => !InHamlet && _combat is null && _map.Contains(herd.Land.Cell),
        };
        _livingSave = null;
        OpenRoads(_living);
        // Chaque groupe d'origine encore en vie est une compagnie du monde, sous son nom.
        foreach (AdventurerPartyResource party in Parties.Where(p => !_deadParties.Contains(p.Name)))
        {
            _living.Companies.Adopt(party.Name, party.Members.Count);
        }

        OpenDepths(_living);

        foreach (ChunkCoord chunk in _settlements.Select(s => s.Cell).Append(HexCoord.Zero).SelectMany(c => ChunkCoord.Of(c, ChunkSize).Around(RegionChunks)).Concat(_world.Loaded).Distinct().ToList())
        {
            SettleChunk(chunk);
        }

        await LiveAbsence(_living);
        LiveOn();
        ShowHerds();
        Log.Info(LogCategory, $"Monde vivant : {_living.Wilds.Herds.Count} populations, {_living.Wilds.Herds.Sum(h => h.Population)} monstres, {_living.Journeys.Count} marchand(s), {(_living.Camp is null ? "pas de bandits" : $"bandits en {_living.Camp.Cell}")}.");
    }

    /// <summary>Jours du monde passés pendant que le joueur était ailleurs.</summary>
    private int _daysAway;

    /// <summary>« --away=30 » : fait comme si le joueur revenait après ce nombre d'heures.</summary>
    private static double HoursAwayOption()
        => OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--away=", System.StringComparison.Ordinal)) is { } away ? away["--away=".Length..].ToFloat() : 0;

    /// <summary>
    /// Les jours d'absence, un par un, sous l'écran de chargement : une ligne chacun. Le reste s'apprendra à la
    /// taverne, comme d'habitude.
    /// </summary>
    private async Task LiveAbsence(LivingWorld living)
    {
        if (_daysAway == 0)
        {
            return;
        }

        LoadingScreen screen = Game.Instance.Loading;
        int days = _daysAway;
        _daysAway = 0;
        screen.TellAbsence(days);
        string[] quiet = GD.Load<LoadingLinesResource>("res://Data/loading_lines.tres").QuietDays;
        HashSet<string> hands = HeldQuests();
        var told = new HashSet<string>();
        for (int left = days - 1; left >= 0; left--)
        {
            double at = PlaySeconds - (left * DayClock.DayLengthSeconds);
            var news = living.Sleep(at, hands).Select(n => n.Text).ToList();
            news.ForEach(_rumors.Spread);
            int day = DayClock.Day(at);
            string line = news.FirstOrDefault(told.Add) ?? (quiet.Length > 0 ? quiet[day % quiet.Length] : string.Empty);
            Log.Info(LogCategory, $"Absence, jour {day + 1} : {news.Count} nouvelle(s). {line}");
            await screen.TellDay(day + 1, line);
            if (!IsInstanceValid(this) || !IsInsideTree())
            {
                throw new System.OperationCanceledException();
            }
        }
    }

    private static Good ToGood(ItemResource item, LivingWorldResource data)
    {
        bool gear = item.Gear != GearKind.None || item.CombatCard is not null || item.EstablishesCamp;
        return new Good(item.Id, item.Name, System.Math.Max(1, item.Price), Freight: !gear && item.Price > 0 && item.Price <= data.DearestFreight && !item.TeachesRecipe, gear);
    }

    /// <summary>Les villages relevés entrent dans la ronde des marchands ; sans bureau de guilde, on n'y affiche rien.</summary>
    private void OpenRoads(LivingWorld living)
    {
        foreach (Settlement town in _settlements.Where(s => s.Data.IsFallen))
        {
            living.Towns[town.Index].IsOpen = LifeOf(town) >= Coach.TradesFrom;
            living.Towns[town.Index].HasBoard = town.Data.Works.Any(w => w.OpensGuild && town.Works.StageOf(w.Id, Today) == WorkStage.Done);
        }
    }

    /// <summary>Ce que les villages relevés envoient aux autres, et qu'on ne fait pas ici.</summary>
    string IVillageHost.OriginOf(string itemId)
        => _living is { } living && Village?.Flows.GetValueOrDefault(itemId) is not > 0f
            ? _settlements.FirstOrDefault(s => s.Data.IsFallen && s != _here && living.Towns[s.Index].IsOpen && s.Data.Flows.GetValueOrDefault(itemId) > 0f)?.Data.Name ?? string.Empty
            : string.Empty;

    private static Township ToTownship(Settlement s) => new(
        new TownPlan(s.Data.Id, s.Data.Name, s.Cell, s.Data.Flows.ToDictionary(f => f.Key, f => (double)f.Value), s.Data.Workshops.Select(w => w.ToWorkshop()).ToList(), s.Data.IsRemote),
        s.Market);

    private IEnumerable<(string Item, int Count)> LootOf(string species, IRandom random)
        => (Species.FirstOrDefault(m => m.Id == species)?.Loot ?? new Godot.Collections.Array<LootEntryResource>())
            .Where(l => l.Item is { Price: > 0 } && random.Next(0, 100) < l.Chance * 100)
            .Select(l => (l.Item!.Id, System.Math.Max(1, l.Min)));

    /// <summary>Déclare les territoires d'un chunk : une espèce et tous ses repaires d'ici.</summary>
    private void SettleChunk(ChunkCoord chunk)
    {
        if (_living is null)
        {
            return;
        }

        IEnumerable<(HexCoord Cell, MonsterResource Data, int Bonus)> placed = Spawns
            .Where(s => s.Monster is not null)
            .Select(s => (Cell: new HexCoord(s.Cell.X, s.Cell.Y), Data: s.Monster!, Bonus: 0))
            .Where(s => ChunkCoord.Of(s.Cell, ChunkSize) == chunk && IsLand(s.Cell));
        foreach (IGrouping<MonsterResource, (HexCoord Cell, MonsterResource Data, int Bonus)> kin in placed.Concat(WildLairs(chunk)).GroupBy(l => l.Data))
        {
            List<HexCoord> cells = kin.Select(l => l.Cell).OrderBy(c => c.Q).ThenBy(c => c.R).ToList();
            MonsterResource data = kin.Key;
            string id = Territory.IdOf(data.Id, cells[0]);
            _lairsOf[id] = (data, cells);
            _living.Wilds.Settle(new Territory(id, data.Id, data.Name, data.Plural, cells[0], data.Level + kin.Max(l => l.Bonus), cells.Count, data.IsBoss || data.TerritoryRadius > 0));
        }
    }

    /// <summary>Espèce et repaires de chaque territoire.</summary>
    private readonly Dictionary<string, (MonsterResource Data, List<HexCoord> Lairs)> _lairsOf = new();

    // ───────────────────────────── Le temps passe ─────────────────────────────

    private void ThinkDirector()
    {
        if (IsGuest || _living is null || _time < _nextLivingAt)
        {
            return;
        }

        _nextLivingAt = _time + 1.0;
        LiveOn();
        if (!InHamlet)
        {
            ShowHerds(most: 3); // le reste viendra à la seconde suivante, sans arrêter l'image
            ShowFugitives();
            TickGreats();
            FormParty();
        }
    }

    /// <summary>Annonces auxquelles personne d'autre ne touche : celles du héros, et des groupes déjà partis.</summary>
    private HashSet<string> HeldQuests() => _guild.ActiveQuests.Select(q => q.Id).Concat(_fates.Away.Select(e => e.QuestId)).ToHashSet();

    private void LiveOn()
    {
        if (_living is not { } living)
        {
            return;
        }

        OpenRoads(living);
        int before = living.LastStep;
        foreach (WorldNews news in living.Advance(PlaySeconds, HeldQuests()))
        {
            Log.Info(LogCategory, $"Nouvelle du pays : {news.Text}");
            _rumors.Spread(news.Text);
        }

        if (living.LastStep != before)
        {
            SendRaiders();
            foreach (QuestDefinition hunt in _guild.ActiveQuests.Where(q => q.Kind == QuestKind.Hunt && StatusNow(q) != QuestStatus.Ready))
            {
                living.Wilds.Beckon(hunt.TargetId, OwnerOf(hunt.Id)?.Cell ?? VillageCell, HuntingGround, WorldDay);
            }
        }

        // Pas pendant qu'on lit le tableau : les papiers ne changent pas sous les yeux.
        if (_reviewedStep != LivingStep && Hall?.Board.IsOpen != true)
        {
            _reviewedStep = LivingStep;
            ReviewQuests();
        }
    }

    /// <summary>Un groupe est rentré, ou pas : le monde s'en ressent.</summary>
    private void TellWorld(Expedition trip)
    {
        if (_living is not { } living || _guild.Quests.FirstOrDefault(q => q.Id == trip.QuestId) is not { } quest)
        {
            return;
        }

        foreach (WorldNews news in living.Returned(quest, trip.Succeeds, trip.Survivors == 0, GroupName(trip.Seed), OwnerOf(quest.Id)?.Index ?? 0, trip.Seed))
        {
            _rumors.Spread(news.Text);
        }
    }

    // ───────────────────────────── Annonces ─────────────────────────────

    /// <summary>Met les tableaux d'accord avec les ennuis du moment. Sans un mot : on les découvre à la guilde.</summary>
    private void ReviewQuests()
    {
        LivingWorld living = _living!;
        var posted = _guild.Quests.Where(q => _guild.IsPosted(q.Id)).ToDictionary(q => q.Id);
        HashSet<string> active = _guild.ActiveQuests.Select(q => q.Id).ToHashSet();
        IReadOnlyList<Trouble> wanted = living.Notable(posted.Keys.ToHashSet(), HeldQuests());
        foreach (string id in posted.Keys.Where(id => !active.Contains(id) && !_fates.IsAway(id) && wanted.All(t => t.Quest.Id != id)))
        {
            OwnerOf(id)?.Board.Remove(id);
            _guild.Withdraw(id);
            Log.Info(LogCategory, $"Annonce retirée ({id}).");
        }

        foreach (QuestDefinition quest in wanted.Select(t => t.Quest))
        {
            bool fresh = !posted.TryGetValue(quest.Id, out QuestDefinition? old);
            if ((fresh || old!.Count != quest.Count || old.Urgent != quest.Urgent) && _guild.Post(quest) && fresh)
            {
                Log.Info(LogCategory, $"Nouvelle annonce à {quest.Village} : « {quest.Title} ».");
            }

            OwnerOf(quest.Id)?.Board.Pin(quest.Id);
        }

        foreach (QuestDefinition quest in _guild.ActiveQuests.Where(q => IsOver(q)).ToList())
        {
            _guild.Abandon(quest.Id);
            _guild.Withdraw(quest.Id);
            OwnerOf(quest.Id)?.Board.Forget(quest.Id);
            _lapsed.Add(quest.Title);
            Log.Info(LogCategory, $"Quête sans objet : {quest.Title}.");
        }

        TellNotices();
    }

    /// <summary>L'ennui s'est réglé sans le héros : sa quête n'a plus de but.</summary>
    private bool IsOver(QuestDefinition quest) => StatusNow(quest) != QuestStatus.Ready && quest.Kind switch
    {
        QuestKind.Alpha => _living!.Wilds.Of(quest.TargetId) is not { Population: > 0 } herd || _veterans.Of(herd.Land.LairKey) is null,
        QuestKind.Raid => _living!.Camp?.QuestId != quest.TargetId,
        QuestKind.Escort => _living!.JourneyFor(quest.TargetId) is not { } trip || (trip.OnRoad && !trip.WithHero),
        _ => false,
    };

    private DungeonSite? SiteOf(string dungeonId) => _dungeonSites.FirstOrDefault(d => d.Data.Id == dungeonId);

    /// <summary>Où aller pour une quête née du monde.</summary>
    private HexCoord? PlaceOf(QuestDefinition quest) => quest.Kind switch
    {
        _ when IsGuest && _told.TryGetValue(quest.Id, out PostedQuest? told) => told is { Q: { } q, R: { } r } ? new HexCoord(q, r) : null,
        QuestKind.Alpha => _living?.Wilds.Of(quest.TargetId)?.Land.Cell,
        QuestKind.Hunt => NearestHerd(s => s == quest.TargetId),
        QuestKind.Gather => _dungeonSites.FirstOrDefault(d => d.Data.Keepsake?.Id == quest.TargetId)?.Cell ?? SourceOf(quest.TargetId),
        QuestKind.Raid => _living?.Camp?.Cell,
        QuestKind.Delve => SiteOf(quest.TargetId)?.Cell,
        QuestKind.Inquiry => Stories.FirstOrDefault(s => s.Id == quest.TargetId) is { } affair ? PlaceOf(affair) : null,
        _ => null,
    };

    /// <summary>Le territoire habité le plus proche du héros.</summary>
    private HexCoord? NearestHerd(System.Func<string, bool> species)
        => _living?.Wilds.Herds.Where(h => h.Population > 0 && species(h.Land.Species)).MinBy(h => h.Land.Cell.DistanceTo(_heroCell))?.Land.Cell;

    /// <summary>Où trouver un objet : sur pied près d'ici, sinon sur les bêtes qui le portent, sinon dans une ruine.</summary>
    private HexCoord? SourceOf(string itemId)
    {
        List<HexCoord> growing = _gatherSpots.Where(s => s.Value.Data.ItemId == itemId && !_gathered.ContainsKey(s.Key)).Select(s => s.Key).ToList();
        if (growing.Count > 0)
        {
            return growing.MinBy(c => c.DistanceTo(_heroCell));
        }

        HashSet<string> bearers = Species.Where(s => s.Loot.Any(l => l.Item?.Id == itemId)).Select(s => s.Id).ToHashSet();
        return NearestHerd(bearers.Contains) ?? (RuinLoot.Any(l => l.Item?.Id == itemId) ? _ruins.Where(r => !_exploredRuins.Contains(r)).Cast<HexCoord?>().MinBy(r => r!.Value.DistanceTo(_heroCell)) : null);
    }

    /// <summary>
    /// Où mène le repère de la quête suivie. Un territoire est grand et ses bêtes bougent : dès que l'une d'elles est
    /// proche, c'est elle qu'il montre (retour de l'auteur, 30/12/2026 : « je ne trouve pas les loups »).
    /// </summary>
    private HexCoord? GuideOf(QuestDefinition quest)
    {
        if (StatusNow(quest) == QuestStatus.Ready)
        {
            return OwnerOf(quest.Id)?.Cell ?? VillageCell;
        }

        return quest.Kind == QuestKind.Hunt
            && _monsters.Where(m => m.Data.Id == quest.TargetId && m.Hp > 0).MinBy(m => m.Cell.DistanceTo(_heroCell)) is { } beast
            && beast.Cell.DistanceTo(_heroCell) <= BeastInReach ? beast.Cell : PlaceOf(quest);
    }

    /// <summary>Autour du village qui paie, il y a toujours de quoi remplir son contrat (dalles).</summary>
    private const int HuntingGround = 22;

    /// <summary>À cette distance (dalles), le repère quitte le territoire pour la bête elle-même.</summary>
    private const int BeastInReach = 8;

    // ───────────────────────────── Populations ─────────────────────────────

    /// <summary>
    /// Autour du héros, il y a autant de monstres que leur population en compte. Ceux qui manquent arrivent
    /// hors de sa vue, ceux en trop s'en vont de même : rien n'apparaît ni ne disparaît sous ses yeux.
    /// </summary>
    /// <param name="most">Combien de bêtes au plus peuvent arriver.</param>
    /// <returns>Combien sont arrivées.</returns>
    private int ShowHerds(int most = int.MaxValue)
    {
        if (_living is not { } living || IsGuest)
        {
            return 0;
        }

        int came = 0;
        foreach (Herd herd in living.Wilds.Herds.Where(h => _map.Contains(h.Land.Cell)))
        {
            List<WorldMonster> here = _monsters.Where(m => m.Herd == herd).ToList();
            bool crowned = _veterans.Of(herd.Land.LairKey) is not null;
            foreach (WorldMonster gone in here.Where(m => !m.Busy && !m.Hunting && !_fog.IsVisible(m.Cell)).OrderBy(m => m.IsAlpha && crowned ? 1 : 0).Take(System.Math.Max(0, here.Count - herd.Population)).ToList())
            {
                _monsters.Remove(gone);
                gone.View.QueueFree();
            }

            // Le territoire a gagné un alpha loin des regards : l'un d'eux sort du lot.
            if (crowned && here.Count > 0 && here.All(m => !m.IsAlpha) && here.FirstOrDefault(m => !m.Busy && !_fog.IsVisible(m.Cell) && _monsters.Contains(m)) is { } chosen)
            {
                _monsters.Remove(chosen);
                chosen.View.QueueFree();
            }

            for (int missing = herd.Population - _monsters.Count(m => m.Herd == herd); missing > 0 && came < most; missing--)
            {
                if (HomeFor(herd) is not { } home)
                {
                    break;
                }

                came++;
                SpawnMonster(_lairsOf[herd.Land.Id].Data, home, herd, crowned && _monsters.All(m => m.Herd != herd || !m.IsAlpha));
            }
        }

        return came;
    }

    /// <summary>Une place libre sur le territoire : au repaire le moins peuplé, à distance des autres, hors de la vue du héros.</summary>
    private HexCoord? HomeFor(Herd herd)
    {
        bool Free(HexCoord c) => _map.IsWalkable(c) && c != _heroCell && !_fog.IsVisible(c) && !InCampZone(c) && PartyAt(c) is null
            && _monsters.All(m => m.Cell.DistanceTo(c) >= (m.Herd == herd ? HerdSpacing : 1) && m.Home != c);
        List<HexCoord> lairs = _lairsOf[herd.Land.Id].Lairs;
        // Les bêtes vivent loin des chemins.
        bool Suits(HexCoord c) => !NearRoad(c);
        // D'abord chacun son repaire ; les suivants s'installent autour, de plus en plus loin.
        return lairs.Where(l => Suits(l) && _monsters.All(m => m.Home != l) && _map.IsWalkable(l) && l != _heroCell && !_fog.IsVisible(l) && !InCampZone(l) && _monsters.All(m => m.Cell != l) && PartyAt(l) is null).Cast<HexCoord?>().FirstOrDefault()
            ?? lairs.SelectMany(l => HexCoord.Range(l, 4).Where(Free).Select(c => (Cell: c, Away: c.DistanceTo(l))))
                .OrderBy(c => Suits(c.Cell) ? 0 : 1).ThenBy(c => c.Away).ThenBy(c => c.Cell.Q).ThenBy(c => c.Cell.R)
                .Select(c => (HexCoord?)c.Cell).FirstOrDefault();
    }

    /// <summary>Ils sont trop : quelques-uns partent chez le voisin, pour de vrai, là où le héros peut les voir.</summary>
    private void SendRaiders()
    {
        foreach (Herd herd in _living!.Wilds.Herds.Where(h => h.RaidOn is not null))
        {
            if (_living.Wilds.Of(herd.RaidOn!) is not { } target)
            {
                continue;
            }

            List<WorldMonster> raiders = _monsters.Where(m => m.Herd == herd && !m.Busy && !m.Hunting).Take(_living.Wilds.Excess(herd) + 1).ToList();
            raiders.ForEach(m => m.ProwlTarget = target.Land.Cell);
            Log.Info(LogCategory, $"Incursion : {herd.Land.Plural} ×{raiders.Count} partent chez {target.Land.Plural}.");
        }
    }

    /// <summary>Un gibier qu'un groupe peut chasser : on laisse toujours les derniers d'une population.</summary>
    /// <remarks>Une bête que le héros a promis d'abattre lui est laissée : c'est son contrat.</remarks>
    private bool IsGame(WorldMonster monster) => !monster.IsMaster && _guild.ActiveQuests.All(q => q.Kind != QuestKind.Hunt || q.TargetId != monster.Data.Id) && (monster.Herd is not { } herd || herd.Land.Loner || herd.Land.Stray || herd.Population > (_living?.Rules.Wild.Survivors ?? 0));

    /// <summary>Un monstre est mort : sa population le perd, et s'il était l'alpha, son trophée tombe.</summary>
    /// <returns>Ce qu'il y a à en dire, si c'était un alpha.</returns>
    private string Bury(WorldMonster monster, bool byHero = true, bool withFriend = false)
    {
        if (monster.Herd is not { } herd)
        {
            return string.Empty;
        }

        _living?.Wilds.Fell(herd.Land.Id, WorldDay);
        if (!monster.IsAlpha || _veterans.Slain(herd.Land.LairKey) is not { } record)
        {
            return string.Empty;
        }

        string text = $"{monster.DisplayName} est tombé.";
        if (byHero)
        {
            Credit(QuestKind.Alpha, herd.Land.Id, 1, withFriend);
            if (record.Spoil is { } spoil)
            {
                _spoils.Add(spoil);
                text += $" Plantée dans son dos, une arme : {WeaponName(spoil.WeaponId)}, qui était à {spoil.Party}. La guilde saura quoi en faire.";
            }
        }

        else if (withFriend)
        {
            // L'ami l'a eu seul : le contrat et l'arme sont à lui.
            TellGuest(new CreditMessage(QuestKind.Alpha, herd.Land.Id, 1, record.Spoil));
        }

        return text;
    }

    private string WeaponName(string id) => _weaponsById.TryGetValue(id, out WeaponResource? weapon) ? weapon.Name : id;

    // ───────────────────────────── Alphas ─────────────────────────────

    /// <summary>L'alpha : plus grand, plus fort, et l'arme de ses victimes encore plantée dans le dos.</summary>
    private void DressAlpha(WorldMonster monster, VeteranRecord? record)
    {
        monster.IsAlpha = true;
        monster.LevelBonus += record?.Levels ?? 0;
        string title = Veterans.Title(record);
        monster.DisplayName = title.Length == 0 ? monster.Data.Name : $"{monster.Data.Name} {title}";
        monster.View.Scale *= HerdAlphaScale;
        WearSpoil(monster, record?.Spoil);
    }

    private void WearSpoil(WorldMonster monster, Spoil? spoil)
    {
        if (spoil is null || !_weaponsById.TryGetValue(spoil.WeaponId, out WeaponResource? weapon) || weapon.Look?.Model?.Instantiate<Node3D>() is not { } blade)
        {
            return;
        }

        blade.Name = "Spoil";
        monster.View.AddChild(blade);
        // Plantée de biais dans le dos, la garde en l'air : on la voit de loin, et on comprend.
        float height = monster.Data.Visual!.LabelHeight / Mathf.Max(0.01f, monster.View.Scale.Y);
        blade.Position = new Vector3(0.06f, height * 0.62f, -0.1f);
        blade.RotationDegrees = new Vector3(158f, 20f, 14f);
        blade.Scale = Vector3.One * (0.85f / Mathf.Max(0.01f, monster.View.Scale.Y));
    }

    private Spoil? SpoilOf(WorldParty party)
        => party.Data.Members.Select(m => m.Weapon).FirstOrDefault(w => w?.Look?.Model is not null && _weaponsById.ContainsKey(w.Id)) is { } weapon
            ? new Spoil(weapon.Id, party.Data.Name)
            : _living?.NewSpoil(party.Data.Name, _lifeRandom);

    /// <summary>
    /// Des monstres ont gagné contre des gens : un seul en tire les leçons, l'alpha du lot s'il y en a un. Il
    /// gagne des niveaux et un titre ; au bout de quelques victoires, il change d'espèce.
    /// </summary>
    private void PromoteWinner(IEnumerable<WorldMonster> winners, string victim, bool victimIsHero, Spoil? spoil = null)
    {
        if (winners.Where(m => m.Herd is not null && !m.IsQuarry && !m.IsGuardian).OrderByDescending(m => m.IsAlpha).ThenByDescending(m => m.Level).FirstOrDefault() is not { } winner)
        {
            return;
        }

        Crown(winner, victim, victimIsHero, rival: false, spoil);
        if (!victimIsHero)
        {
            _rumors.Spread(spoil is null
                ? $"Mauvaise journée pour {victim} : {winner.DisplayName} a gagné le combat. La bête est passée au niveau {winner.Level}, et ça lui a ouvert l'appétit."
                : $"Mauvaise journée pour {victim} : {winner.DisplayName} a gagné, et se promène avec une de leurs armes dans le dos. Je ne plaisante pas.");
        }
    }

    /// <summary>Querelle finie : une espèce faible qui en a battu une plus forte y gagne un alpha.</summary>
    private void CrownUnderdog(List<WorldMonster> sideA, List<WorldMonster> sideB)
    {
        List<WorldMonster> Alive(List<WorldMonster> side) => side.Where(m => _monsters.Contains(m) && m.Hp > 0).ToList();
        (List<WorldMonster> won, List<WorldMonster> lost) = Alive(sideB).Count == 0 ? (Alive(sideA), sideB) : (Alive(sideB), sideA);
        if (won.Count > 0 && Alive(lost).Count == 0 && won[0].Data.Level < lost[0].Data.Level
            && won.Where(m => m.Herd is not null).OrderByDescending(m => m.IsAlpha).FirstOrDefault() is { } winner)
        {
            Crown(winner, lost[0].Data.Name, victimIsHero: false, rival: true, null);
            _rumors.Spread($"Combat de bêtes, {winner.Data.Name.ToLowerInvariant()} contre {lost[0].Data.Name.ToLowerInvariant()} : c'est le plus faible qui a gagné. Le voilà alpha des siens.");
        }
    }

    private void Crown(WorldMonster winner, string victim, bool victimIsHero, bool rival, Spoil? spoil)
    {
        string before = winner.DisplayName;
        (VeteranRecord record, bool evolved) = _veterans.RecordVictory(winner.LairKey, victim, victimIsHero, winner.Data.EvolvesInto?.Id, rival, spoil);
        if (evolved)
        {
            // Il se retire sur son territoire, et en revient transformé dès qu'on ne le regarde plus.
            string next = winner.Data.EvolvesInto?.Name ?? "?";
            _monsters.Remove(winner);
            BuryView(winner.View);
            Log.Info(LogCategory, $"{before} évolue en {next} ({record.Victories} victoires).");
            if (victimIsHero)
            {
                Hud.Flash("UN MONSTRE ÉVOLUE", $"{before} t'a vaincu… et se transforme en {next}.", 3.0);
            }
            else
            {
                _rumors.Spread($"{before} a eu raison de {victim}. Depuis, ce n'est plus la même bête : on parle de {next}.");
            }

            return;
        }

        int level = winner.Level;
        winner.LevelBonus = (winner.Herd!.Land.Level - winner.Data.Level > 0 ? winner.Herd.Land.Level - winner.Data.Level : 0) + record.Levels;
        winner.Hp = System.Math.Min(winner.MaxHp, winner.Hp + ((winner.Level - level) * 3));
        winner.DisplayName = $"{winner.Data.Name} {Veterans.Title(record)}";
        if (!winner.IsAlpha)
        {
            winner.IsAlpha = true;
            winner.View.Scale *= HerdAlphaScale;
        }

        if (winner.View.GetNodeOrNull("Spoil") is null)
        {
            WearSpoil(winner, record.Spoil);
        }

        Log.Info(LogCategory, $"{before} devient {winner.DisplayName} (niveau {winner.Level}).");
    }

    // ───────────────────────────── Bandits (voir aussi WorldController.Bandits.cs) ─────────────────────────────

    /// <summary>Un creux au bord de la route, entre deux villages : assez près pour voler, assez loin pour se cacher.</summary>
    private HexCoord? FindHideout(IRandom random)
    {
        if (_settlements.Count < 2)
        {
            return null;
        }

        HexCoord from = _settlements[0].Cell, to = _settlements[1].Cell;
        System.Numerics.Vector2 a = Grid.Layout.HexToWorld(from), b = Grid.Layout.HexToWorld(to);
        List<HexCoord> spots = HexCoord.Range(from, from.DistanceTo(to))
            .Where(c => IsLand(c) && !InVillage(c) && c.DistanceTo(_camp) > 3 && c.DistanceTo(HexCoord.Zero) > 5
                && _settlements.All(s => s.Cell.DistanceTo(c) >= Mathf.Max(5, s.Data.SafeRadius + 2)) && !_ruins.Concat(_dungeonSites.Select(d => d.Cell)).Any(r => r.DistanceTo(c) <= 2) && !_activeLairs.ContainsKey(c)
                && c.Neighbors().All(IsLand) && c != _heroCell && _world.CellAt(c).Feature == HexFeature.None)
            .Where(c =>
            {
                System.Numerics.Vector2 p = Grid.Layout.HexToWorld(c);
                float share = System.Numerics.Vector2.Dot(p - a, b - a) / (b - a).LengthSquared();
                float away = System.Numerics.Vector2.Distance(p, a + ((b - a) * share)) / Grid.TileScale;
                return share is > 0.25f and < 0.75f && away is > 3.2f and < 9f;
            })
            .OrderBy(c => c.Q).ThenBy(c => c.R).ToList();
        return spots.Count == 0 ? null : spots[random.Next(0, spots.Count)];
    }
}
