using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Saves;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>
/// Vie du monde, hors du héros : groupes d'aventuriers qui chassent, querelles de territoire
/// entre espèces de monstres, ruines à fouiller (notes de conception §9, « monde vivant »).
/// </summary>
/// <remarks>
/// <para>
/// Partie du <see cref="WorldController"/> mise à part pour la lisibilité : elle partage son
/// état (monstres, brouillard, carte). Les règles viennent de <see cref="WorldLife"/>.
/// </para>
/// <para>
/// Les combats sans le héros sont <b>calculés d'un coup</b> avec les vraies règles de combat
/// (<see cref="WorldLife.ResolveSkirmish"/>), puis montrés comme une courte mêlée sur la carte,
/// avec un emblème au-dessus. Les morts disparaissent, les survivants gardent leurs blessures :
/// un loup sorti d'une querelle avec des slimes arrive affaibli face au héros. Les monstres tués
/// ainsi reviennent plus tard à leur repaire (ceux que tue le héros aussi, mais bien plus tard).
/// </para>
/// </remarks>
public partial class WorldController
{
    /// <summary>Groupes d'aventuriers non joueurs qui parcourent la zone.</summary>
    [ExportGroup("Vie du monde")]
    [Export]
    public Godot.Collections.Array<AdventurerPartyResource> Parties { get; set; } = new();

    /// <summary>Nombre de ruines placées dans la zone (moins s'il manque de place).</summary>
    [Export(PropertyHint.Range, "0,20")]
    public int RuinCount { get; set; } = 4;

    /// <summary>Pièce centrale d'une ruine (bâtiment effondré…), tirée tour à tour.</summary>
    [Export]
    public Godot.Collections.Array<PackedScene> RuinModels { get; set; } = new();

    /// <summary>Débris éparpillés autour (murets, pierres…).</summary>
    [Export]
    public Godot.Collections.Array<PackedScene> RuinDebris { get; set; } = new();

    /// <summary>Ce qu'on trouve en fouillant une ruine (chaque ligne est tirée une fois).</summary>
    [Export]
    public Godot.Collections.Array<LootEntryResource> RuinLoot { get; set; } = new();

    /// <summary>Emblème affiché au-dessus d'un combat lointain.</summary>
    [Export]
    public Texture2D? SkirmishMarker { get; set; }

    /// <summary>Délai (s) avant qu'un monstre tué par d'autres créatures revienne à son repaire.</summary>
    [Export(PropertyHint.Range, "5,600")]
    public float MonsterRespawnDelay { get; set; } = 75f;

    /// <summary>Délai (s) avant qu'un repaire vidé par le héros se repeuple (plus long : c'est une vraie victoire).</summary>
    [Export(PropertyHint.Range, "5,3600")]
    public float HeroKillRespawnDelay { get; set; } = 240f;

    /// <summary>Chance (sur 100, à chaque réflexion) qu'un monstre parte rôder chez une espèce voisine.</summary>
    [Export(PropertyHint.Range, "0,100")]
    public int ProwlChance { get; set; } = 6;

    /// <summary>Vitesse de marche des aventuriers.</summary>
    [Export(PropertyHint.Range, "0.5,10")]
    public float PartyWalkSpeed { get; set; } = 3.2f;

    /// <summary>Durée (s) de la mêlée montrée pour un combat lointain.</summary>
    private const double SkirmishShowTime = 3.2;

    /// <summary>Écart (unités) des membres d'un groupe autour du centre de leur dalle.</summary>
    private const float PartySpread = 1.8f;

    private static readonly Color PartyLabelColor = new(0.62f, 0.86f, 1f);

    private readonly List<WorldParty> _parties = new();
    private readonly List<HexCoord> _ruins = new();
    private readonly HashSet<HexCoord> _exploredRuins = new();
    private readonly List<LootDrop> _ruinDrops = new();
    private readonly List<(MonsterResource Data, HexCoord Home, double At)> _monsterRespawns = new();
    private readonly List<(AdventurerPartyResource Data, double At)> _partyRespawns = new();
    private readonly SeededRandom _lifeRandom = new(7);

    /// <summary>Un groupe d'aventuriers présent dans le monde (il occupe une dalle).</summary>
    private sealed class WorldParty
    {
        public required AdventurerPartyResource Data { get; init; }

        public List<PartyMember> Members { get; } = new();

        public HexCoord Cell { get; set; }

        public bool IsMoving { get; set; }

        public bool Busy { get; set; }

        public double NextThinkAt { get; set; }

        /// <summary>Ruine visée quand il n'y a rien à chasser (tournée de ruine en ruine).</summary>
        public int RuinIndex { get; set; }

        /// <summary>Fin de l'escorte payée à la guilde (temps de jeu ; 0 : aucune).</summary>
        public double EscortUntil { get; set; }

        /// <summary>Partie à deux : le pair réseau qui pilote ce « groupe » (le héros de l'invité).</summary>
        public long? RemotePeer { get; set; }

        /// <summary>Identifiant réseau (instantanés).</summary>
        public int NetId { get; init; }
    }

    private sealed class PartyMember
    {
        public required AdventurerResource Data { get; init; }

        public required UnitView View { get; init; }

        /// <summary>Place du membre sur la dalle, autour du centre.</summary>
        public required Vector3 Offset { get; init; }

        public int Hp { get; set; }

        /// <summary>Héros de l'invité : son mana (compté) et la puissance de ses sorts.</summary>
        public int? Mana { get; set; }

        public int SpellPower { get; set; }

        /// <summary>Sorts lancés pendant le dernier combat, à lui rapporter.</summary>
        public int Casts { get; set; }
    }

    /// <summary>Un participant à un combat lointain, et ce qu'il faut faire de son résultat.</summary>
    private sealed record SkirmishFighter(UnitView View, Combatant Combatant, string Animation, System.Action<Combatant> Apply);

    // ───────────────────────────── Mise en place ─────────────────────────────

    private void SetUpWorldLife()
    {
        foreach (LootEntryResource entry in RuinLoot)
        {
            if (entry.Item is { } item)
            {
                _itemsById[item.Id] = item;
                _ruinDrops.Add(new LootDrop("ruins", item.Id, entry.Chance, entry.Min, entry.Max));
            }
        }

        // Les ruines évitent le départ, le camp, les repaires et les points de départ des groupes.
        List<HexCoord> avoid = Spawns.Select(s => new HexCoord(s.Cell.X, s.Cell.Y))
            .Concat(Parties.Select(p => new HexCoord(p.Start.X, p.Start.Y)))
            .Append(HexCoord.Zero)
            .Append(_camp)
            .Concat(VillageCells())
            .ToList();
        _ruins.AddRange(WorldLife.PlaceRuins(_world.Core, RuinCount, Seed + 101, avoid));
        for (int i = 0; i < _ruins.Count; i++)
        {
            BuildRuin(_ruins[i], i);
        }

        // Les groupes d'origine qui ont péri ne reviennent pas ; ceux formés depuis par la guilde, si.
        foreach (AdventurerPartyResource party in Parties.Where(p => !_deadParties.Contains(p.Name)))
        {
            SpawnParty(party);
        }

        foreach (RecruitedPartySave recruited in _recruited.ToList())
        {
            SpawnRecruitedParty(recruited);
        }

        Log.Info(LogCategory, $"Vie du monde : {_ruins.Count} ruines ({string.Join(" ", _ruins)}), {_parties.Count} groupe(s) d'aventuriers.");
    }

    /// <summary>Crée un monstre à son repaire (au chargement, ou quand il revient après sa mort).</summary>
    /// <param name="data">Espèce.</param>
    /// <param name="home">Repaire.</param>
    /// <param name="at">Dalle d'apparition (le repaire par défaut).</param>
    /// <param name="offspring">Petit né d'une meute (directeur) : il ne revient pas après sa mort.</param>
    private void SpawnMonster(MonsterResource data, HexCoord home, HexCoord? at = null, bool offspring = false)
    {
        // En invité, les monstres viennent des instantanés de l'hôte.
        if (IsGuest)
        {
            return;
        }

        // Un vétéran qui a évolué revient sous sa nouvelle forme, avec ses niveaux et son titre.
        data = LairSpecies(data, home);
        (int bonus, string name) = LairIdentity(data, home);
        UnitView view = UnitView.Create(data.Visual!, data.Id);
        AddChild(view);
        HexCoord cell = at ?? home;
        view.GlobalPosition = Grid.CellToWorld(cell);
        view.FaceTowards(Grid.CellToWorld(_heroCell));
        view.Visible = _fog.IsVisible(cell) && _combat is null;
        var monster = new WorldMonster { NetId = _nextNetId++, Data = data, View = view, Home = home, Cell = cell, Offspring = offspring, LevelBonus = bonus, DisplayName = name, NextThinkAt = _time + 1.5 + _random.Next(0, 20) / 10.0 };
        monster.Hp = monster.MaxHp;
        _monsters.Add(monster);
    }

    private void SpawnParty(AdventurerPartyResource data)
    {
        if (IsGuest)
        {
            return;
        }

        // Un départ tombé dans l'eau (le monde peut changer) : la dalle libre la plus proche.
        var wanted = new HexCoord(data.Start.X, data.Start.Y);
        HexCoord start = HexCoord.Range(wanted, 3)
            .Where(c => _map.IsWalkable(c) && c != _camp && _monsters.All(m => m.Cell != c) && PartyAt(c) is null)
            .OrderBy(c => c.DistanceTo(wanted)).ThenBy(c => c.Q).ThenBy(c => c.R)
            .DefaultIfEmpty(wanted)
            .First();
        var party = new WorldParty { Data = data, Cell = start, NetId = _nextNetId++, NextThinkAt = _time + 2.0, RuinIndex = _parties.Count };
        int count = data.Members.Count;
        for (int i = 0; i < count; i++)
        {
            AdventurerResource member = data.Members[i];
            if (member.Visual is null)
            {
                Log.Error(LogCategory, $"Aventurier sans apparence : {member.Id}.");
                continue;
            }

            // Les membres se tiennent en cercle sur la dalle, le premier devant.
            float angle = Mathf.Tau * i / System.Math.Max(1, count) + 0.4f;
            var offset = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * (count > 1 ? PartySpread : 0f);
            UnitView view = UnitView.Create(member.Visual, member.Id);
            AddChild(view);
            view.GlobalPosition = Grid.OnGround(Grid.CellToWorld(start) + offset);
            view.SetLabel(member.Name, PartyLabelColor);
            view.Visible = false;
            party.Members.Add(new PartyMember { Data = member, View = view, Offset = offset, Hp = member.MaxHp });
        }

        if (party.Members.Count > 0)
        {
            _parties.Add(party);
        }
    }

    /// <summary>
    /// Pose une ruine : une pièce centrale et quelques débris. Les décors sont enfants de la grille,
    /// donc voilés par le brouillard et masqués pendant les combats, comme les arbres.
    /// </summary>
    private void BuildRuin(HexCoord cell, int index)
    {
        if (RuinModels.Count > 0)
        {
            Grid.AddProp(RuinModels[index % RuinModels.Count], cell, Vector3.Zero, 60f * (index % 6), Grid.TileScale * 0.75f);
        }

        for (int i = 0; i < 3 && RuinDebris.Count > 0; i++)
        {
            float angle = Mathf.Tau * (i + index * 0.37f) / 3f;
            var offset = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * Grid.TileScale * 0.55f;
            Grid.AddProp(RuinDebris[(index + i) % RuinDebris.Count], cell, offset, Mathf.RadToDeg(angle) + 90f, Grid.TileScale * 0.4f);
        }
    }

    // ───────────────────────────── Requêtes ─────────────────────────────

    private IEnumerable<HexCoord> PartyCells() => _parties.Select(p => p.Cell);

    private WorldParty? PartyAt(HexCoord cell) => _parties.FirstOrDefault(p => p.Cell == cell);

    private static HexCoord? ParseCell(string text)
    {
        string[] parts = text.Split(',');
        return parts.Length == 2 && int.TryParse(parts[0], out int q) && int.TryParse(parts[1], out int r) ? new HexCoord(q, r) : null;
    }

    /// <summary>Cases occupées, pour les pas d'un groupe (on n'entre jamais dans le feu de camp).</summary>
    private HashSet<HexCoord> PartyBlockedCells(WorldParty except)
    {
        HashSet<HexCoord> cells = _monsters.Select(m => m.Cell).ToHashSet();
        cells.UnionWith(_parties.Where(p => p != except).Select(p => p.Cell));
        cells.Add(_heroCell);
        cells.Add(_camp);
        cells.UnionWith(_villageBuildingCells);
        return cells;
    }

    // ───────────────────────────── Réflexion ─────────────────────────────

    private void ThinkWorldLife()
    {
        foreach (WorldParty party in _parties.ToList())
        {
            if (party.RemotePeer is null && !party.IsMoving && !party.Busy && _time >= party.NextThinkAt)
            {
                ThinkParty(party);
            }
        }

        // Retours : un monstre revient à son repaire libre, hors de la vue du héros.
        for (int i = _monsterRespawns.Count - 1; i >= 0; i--)
        {
            (MonsterResource data, HexCoord home, double at) = _monsterRespawns[i];
            if (_time >= at && _map.Contains(home) && !_fog.IsVisible(home) && _monsters.All(m => m.Cell != home) && PartyAt(home) is null && home != _heroCell)
            {
                _monsterRespawns.RemoveAt(i);
                _defeatedSpawns.Remove(Isekai.Simulation.Saves.SaveCodec.SpawnKey(data.Id, home));
                SpawnMonster(data, home);
            }
        }

        for (int i = _partyRespawns.Count - 1; i >= 0; i--)
        {
            (AdventurerPartyResource data, double at) = _partyRespawns[i];
            var start = new HexCoord(data.Start.X, data.Start.Y);
            if (_time >= at && PartyAt(start) is null && _monsters.All(m => m.Cell != start))
            {
                _partyRespawns.RemoveAt(i);
                SpawnParty(data);
                RefreshWorldLifeVisibility();
            }
        }
    }

    /// <summary>
    /// Un groupe d'aventuriers : blessé, il rentre se soigner au camp ; sinon il chasse le monstre
    /// le plus proche à sa portée, ou fait la tournée des ruines.
    /// </summary>
    private void ThinkParty(WorldParty party)
    {
        party.NextThinkAt = _time + 1.4 + _lifeRandom.Next(0, 10) / 10.0;
        if (ThinkEscort(party))
        {
            return;
        }

        bool wounded = party.Members.Any(m => m.Hp * 2 < m.Data.MaxHp);
        if (wounded)
        {
            if (party.Cell.DistanceTo(_camp) <= CampSafeRadius)
            {
                foreach (PartyMember member in party.Members)
                {
                    member.Hp = member.Data.MaxHp;
                }

                Log.Info(LogCategory, $"{party.Data.Name} se soigne au camp.");
                return;
            }

            StepParty(party, _camp);
            return;
        }

        WorldMonster? prey = _monsters
            .Where(m => !m.Busy && !m.IsMoving && !InCampZone(m.Cell))
            .Where(m => m.Cell.DistanceTo(party.Cell) <= party.Data.HuntRange)
            .OrderBy(m => m.Cell.DistanceTo(party.Cell))
            .FirstOrDefault();
        if (prey is not null)
        {
            if (prey.Cell.DistanceTo(party.Cell) <= 1)
            {
                List<WorldMonster> pack = PackOf(prey);
                if (party.Cell.DistanceTo(_heroCell) <= HelpRange && !InCampZone(_heroCell))
                {
                    PreparePartyHunt(party, prey, pack);
                }
                else
                {
                    StartPartyHunt(party, prey, pack);
                }
            }
            else
            {
                StepParty(party, prey.Cell);
            }

            return;
        }

        if (_ruins.Count == 0)
        {
            return;
        }

        HexCoord ruin = _ruins[party.RuinIndex % _ruins.Count];
        if (party.Cell == ruin || !StepParty(party, ruin))
        {
            party.RuinIndex++;
        }
    }

    /// <summary>Un pas du groupe vers la destination ; faux s'il ne peut pas avancer.</summary>
    private bool StepParty(WorldParty party, HexCoord destination)
    {
        if (WorldLife.StepToward(_map, party.Cell, destination, PartyBlockedCells(party)) is not { } step)
        {
            return false;
        }

        MoveParty(party, step);
        return true;
    }

    private async void MoveParty(WorldParty party, HexCoord cell)
    {
        party.IsMoving = true;
        bool visible = _combat is null && (_fog.IsVisible(party.Cell) || _fog.IsVisible(cell));
        party.Cell = cell; // la case est réservée dès le départ
        Vector3 center = Grid.CellToWorld(cell);
        var walks = new List<Task>();
        foreach (PartyMember member in party.Members)
        {
            member.View.Visible = visible;
            walks.Add(member.View.MoveAlong(new[] { center + member.Offset }, PartyWalkSpeed));
        }

        await Task.WhenAll(walks);
        party.IsMoving = false;
        RefreshWorldLifeVisibility();
    }

    /// <summary>
    /// Querelle de territoire et incursions. Un monstre collé à une autre espèce, sur le
    /// territoire de l'un des deux, l'attaque ; parfois, un monstre part rôder vers le repaire
    /// d'une espèce voisine ; trop loin de chez lui, il y retourne. Vrai si le monstre a agi.
    /// </summary>
    private bool ThinkTerritory(WorldMonster monster)
    {
        WorldMonster? rival = _monsters.FirstOrDefault(other => other != monster && !other.Busy && !other.IsMoving
            && WorldLife.IsTerritorialClash(monster.Data.Id, monster.Cell, monster.Home, monster.Data.WanderRadius, other.Data.Id, other.Cell, other.Home, other.Data.WanderRadius));
        if (rival is not null)
        {
            StartTerritorialClash(monster, rival);
            return true;
        }

        if (monster.ProwlTarget is null && _random.Next(0, 100) < ProwlChance)
        {
            // Le repaire d'une autre espèce le plus proche.
            monster.ProwlTarget = _monsters.Where(m => m.Data.Id != monster.Data.Id)
                .Select(m => (HexCoord?)m.Home)
                .OrderBy(h => h!.Value.DistanceTo(monster.Cell))
                .FirstOrDefault();
        }

        if (monster.ProwlTarget is { } target)
        {
            if (monster.Cell.DistanceTo(target) <= 1 || WorldLife.StepToward(_map, monster.Cell, target, OccupiedCells(monster)) is not { } step)
            {
                monster.ProwlTarget = null; // arrivé (ou bloqué) : il rentrera ensuite
                return true;
            }

            MoveMonster(monster, step);
            return true;
        }

        // Loin de chez lui (après une incursion) : il rentre.
        if (monster.Cell.DistanceTo(monster.Home) > monster.Data.WanderRadius)
        {
            if (WorldLife.StepToward(_map, monster.Cell, monster.Home, OccupiedCells(monster)) is { } back)
            {
                MoveMonster(monster, back);
            }

            return true;
        }

        // Au repaire, il panse ses plaies.
        if (monster.Hp < monster.MaxHp && monster.Cell.DistanceTo(monster.Home) <= 1)
        {
            monster.Hp = System.Math.Min(monster.MaxHp, monster.Hp + 2);
        }

        return false;
    }

    // ───────────────────────────── Combats lointains ─────────────────────────────

    /// <summary>Le monstre et ses congénères collés à lui (une meute se défend ensemble).</summary>
    private List<WorldMonster> PackOf(WorldMonster monster)
        => _monsters.Where(m => m == monster || (!m.Busy && !m.IsMoving && m.Data.Id == monster.Data.Id && m.Cell.DistanceTo(monster.Cell) <= 1))
            .OrderBy(m => m == monster ? 0 : 1)
            .ToList();

    private void StartTerritorialClash(WorldMonster attacker, WorldMonster defender)
    {
        List<WorldMonster> sideA = PackOf(attacker);
        List<WorldMonster> sideB = PackOf(defender).Where(m => !sideA.Contains(m)).ToList();
        attacker.ProwlTarget = null;
        Log.Info(LogCategory, $"Querelle de territoire : {attacker.Data.Name} ×{sideA.Count} contre {defender.Data.Name} ×{sideB.Count}.");

        var cardData = new Dictionary<CardDefinition, CardResource>();
        var fighters = new List<SkirmishFighter>();
        AddMonsters(fighters, sideA, Team.Monsters, 0, cardData);
        AddMonsters(fighters, sideB, Team.Rivals, 1, cardData);
        string text = $"{attacker.DisplayName} contre {defender.DisplayName} : une querelle de territoire !";
        RunSkirmish(fighters, attacker.Cell, defender.Cell, text);
    }

    private void StartPartyHunt(WorldParty party, WorldMonster prey, List<WorldMonster> pack)
    {
        Log.Info(LogCategory, $"{party.Data.Name} attaque : {prey.Data.Name} ×{pack.Count}.");

        var cardData = new Dictionary<CardDefinition, CardResource>();
        var fighters = new List<SkirmishFighter>();
        IReadOnlyList<HexCoord> starts = WorldLife.SkirmishStarts(0, party.Members.Count);
        int id = 1;
        party.Busy = true;
        party.Members.ForEach(m => m.View.Armed = true);
        foreach ((PartyMember member, HexCoord start) in party.Members.Zip(starts))
        {
            var combatant = new Combatant(id++, member.Data.Name, member.Data.Id, Team.Adventurers, member.Data.Level, member.Data.MaxHp, member.Data.DecisionPoints, start, ToDeck(member.Data.Deck, cardData), new SeededRandom(_lifeRandom.Next(1, int.MaxValue)), member.Data.ToAiProfile(), member.Hp)
            {
                WeaponPower = member.Data.Weapon?.Power ?? 0,
                SpellPower = member.Data.Weapon?.SpellPower ?? 0,
                CritChance = member.Data.Weapon?.CritChance ?? 0,
            };
            fighters.Add(new SkirmishFighter(member.View, combatant, AttackAnimation(member.Data.Deck), result =>
            {
                member.Hp = result.Hp;
                // Le héros de l'invité ne meurt pas pour de bon : il se réveillera au village.
                if (!result.IsAlive && party.RemotePeer is null)
                {
                    party.Members.Remove(member);
                    BuryView(member.View);
                }
            }));
        }

        AddMonsters(fighters, pack, Team.Monsters, 1, cardData, firstId: id);
        string text = $"{party.Data.Name} affronte {prey.DisplayName}{(pack.Count > 1 ? $" ×{pack.Count}" : string.Empty)}.";
        RunSkirmish(fighters, party.Cell, prey.Cell, text, () =>
        {
            party.Busy = false;
            SheatheWeapons(party);
            party.NextThinkAt = _time + 1.5;
            SellPartyLoot(pack);
            if (party.RemotePeer is not null)
            {
                bool won = pack.All(m => !_monsters.Contains(m));
                int xp = won ? pack.Sum(m => m.Level * 6) : 0;
                ReportToGuest(party, won ? $"{prey.DisplayName} est vaincu." : $"{prey.DisplayName} a eu le dessus.", won, xp);
                if (!won && party.Members[0].Hp == party.Members[0].Data.MaxHp)
                {
                    foreach (WorldMonster winner in pack.Where(m => _monsters.Contains(m)).ToList())
                    {
                        PromoteVeteran(winner, party.Data.Name, victimIsHero: true);
                    }
                }

                return;
            }

            if (party.Members.Count == 0)
            {
                // Groupe anéanti : il a péri pour de bon ; la guilde en formera un autre (directeur).
                _parties.Remove(party);
                foreach (WorldMonster winner in pack.Where(m => _monsters.Contains(m) && m.Hp > 0).ToList())
                {
                    PromoteVeteran(winner, party.Data.Name, victimIsHero: false);
                }

                PartyPerished(party.Data.Name);
                Log.Info(LogCategory, $"{party.Data.Name} a été anéanti.");
            }
        });
    }

    private void AddMonsters(List<SkirmishFighter> fighters, List<WorldMonster> monsters, Team team, int side, Dictionary<CardDefinition, CardResource> cardData, int firstId = 100)
    {
        IReadOnlyList<HexCoord> starts = WorldLife.SkirmishStarts(side, monsters.Count);
        int id = firstId + side * 50;
        foreach ((WorldMonster monster, HexCoord start) in monsters.Zip(starts))
        {
            monster.Busy = true;
            var combatant = new Combatant(id++, monster.DisplayName, monster.Data.Id, team, monster.Level, monster.MaxHp, monster.Data.DecisionPoints, start, ToDeck(monster.Data.Deck, cardData), new SeededRandom(_lifeRandom.Next(1, int.MaxValue)), monster.Data.ToAiProfile(), monster.Hp) { Armor = monster.Data.Armor, CritChance = monster.Data.CritChance };
            fighters.Add(new SkirmishFighter(monster.View, combatant, AttackAnimation(monster.Data.Deck), result =>
            {
                monster.Busy = false;
                monster.Hp = result.Hp;
                monster.NextThinkAt = _time + 2.0;
                if (!result.IsAlive)
                {
                    // Tué par d'autres créatures : il reviendra (ce n'est pas une victoire du héros).
                    if (team == Team.Monsters && SlayVeteran(monster) is { Length: > 0 } fall)
                    {
                        Core.Log.Info(LogCategory, fall);
                    }

                    _monsters.Remove(monster);
                    if (!monster.Offspring)
                    {
                        _monsterRespawns.Add((monster.Data, monster.Home, _time + MonsterRespawnDelay));
                    }

                    BuryView(monster.View);
                }
            }));
        }
    }

    /// <summary>
    /// Calcule le combat d'un coup, montre une courte mêlée (gestes d'attaque, emblème au-dessus),
    /// puis applique le résultat.
    /// </summary>
    private async void RunSkirmish(List<SkirmishFighter> fighters, HexCoord cellA, HexCoord cellB, string text, System.Action? done = null)
    {
        SkirmishResult result = WorldLife.ResolveSkirmish(WorldLife.SkirmishArena(), fighters.Select(f => f.Combatant), Rules.ToRules(), new SeededRandom(_lifeRandom.Next(1, int.MaxValue)));
        string winner = result.Winner is { } team ? fighters.First(f => f.Combatant.Team == team).Combatant.Name : "personne";
        Log.Info(LogCategory, $"Combat lointain terminé en {result.Rounds} tour(s) : victoire de {winner}.");

        bool seen = _combat is null && (_fog.IsVisible(cellA) || _fog.IsVisible(cellB));
        if (seen)
        {
            Hud.Flash("COMBAT", text, 2.2);
        }

        Vector3 middle = (Grid.CellToWorld(cellA) + Grid.CellToWorld(cellB)) / 2f;
        MeshInstance3D? marker = CreateSkirmishMarker(middle);

        // Chaque camp se tourne vers l'autre et frappe, en décalé.
        Vector3 Center(Team side) => fighters.Where(f => f.Combatant.Team == side).Select(f => f.View.GlobalPosition).Aggregate(Vector3.Zero, (a, b) => a + b)
            / System.Math.Max(1, fighters.Count(f => f.Combatant.Team == side));
        foreach (SkirmishFighter fighter in fighters)
        {
            Team foe = fighters.First(f => f.Combatant.Team != fighter.Combatant.Team).Combatant.Team;
            fighter.View.FaceTowards(Center(foe));
        }

        double end = _time + SkirmishShowTime;
        while (_time < end && IsInsideTree())
        {
            SkirmishFighter striker = fighters[_lifeRandom.Next(0, fighters.Count)];
            _ = striker.View.PlayAction(striker.Animation);
            await ToSignal(GetTree().CreateTimer(0.35), SceneTreeTimer.SignalName.Timeout);
            fighters.Where(f => f.Combatant.Team != striker.Combatant.Team).ElementAtOrDefault(_lifeRandom.Next(0, 3))?.View.PlayHit();
            await ToSignal(GetTree().CreateTimer(0.3), SceneTreeTimer.SignalName.Timeout);
        }

        marker?.QueueFree();
        foreach (SkirmishFighter fighter in fighters)
        {
            fighter.Apply(fighter.Combatant);
        }

        done?.Invoke();
        if (seen && _combat is null)
        {
            Hud.Flash("COMBAT", $"Victoire : {winner}.", 1.6);
        }

        RefreshWorldLifeVisibility();
    }

    /// <summary>Emblème lumineux (deux épées croisées) qui flotte et pulse au-dessus d'un combat.</summary>
    private MeshInstance3D? CreateSkirmishMarker(Vector3 position)
    {
        if (SkirmishMarker is null)
        {
            return null;
        }

        var marker = new MeshInstance3D
        {
            Name = "SkirmishMarker",
            Mesh = new QuadMesh { Size = Vector2.One * 3.2f },
            // Mélange additif : le fond noir de l'image disparaît, seule la lumière reste.
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoTexture = SkirmishMarker,
                BlendMode = BaseMaterial3D.BlendModeEnum.Add,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled,
                NoDepthTest = true,
                // Sans cela, le brouillard d'ambiance colore le fond noir et le carré devient visible.
                DisableFog = true,
            },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        // Enfant de la grille : voilé et masqué avec elle (brouillard, combat du héros).
        Grid.AddChild(marker);
        marker.GlobalPosition = position + Vector3.Up * 3f;
        marker.Visible = _combat is null && _fog.IsVisible(Grid.WorldToCell(position));

        Tween pulse = marker.CreateTween().SetLoops();
        pulse.TweenProperty(marker, "scale", Vector3.One * 1.2f, 0.4).SetTrans(Tween.TransitionType.Sine);
        pulse.TweenProperty(marker, "scale", Vector3.One * 0.9f, 0.4).SetTrans(Tween.TransitionType.Sine);
        return marker;
    }

    /// <summary>Animation d'attaque d'une créature : celle de la première carte qui en a une.</summary>
    private static string AttackAnimation(IEnumerable<CardResource> deck)
        => deck.Select(c => c.AnimationName).FirstOrDefault(a => !string.IsNullOrEmpty(a)) ?? string.Empty;

    private async void BuryView(UnitView view)
    {
        if (view.Visible)
        {
            await view.Die();
            await view.FadeOut();
        }

        view.QueueFree();
    }

    // ───────────────────────────── Affichage ─────────────────────────────

    /// <summary>Les aventuriers ne se voient que sur une dalle visible (comme les monstres).</summary>
    private void RefreshWorldLifeVisibility()
    {
        if (_combat is not null)
        {
            return;
        }

        RefreshVillagersVisibility();

        foreach (WorldParty party in _parties)
        {
            bool visible = _fog.IsVisible(party.Cell);
            foreach (PartyMember member in party.Members)
            {
                member.View.Visible = visible;
            }
        }
    }

    private static void SheatheWeapons(WorldParty party) => party.Members.ForEach(m => m.View.Armed = false);

    private void HideWorldLife()
    {
        HideVillagers();
        foreach (PartyMember member in _parties.SelectMany(p => p.Members))
        {
            member.View.Visible = false;
        }
    }

    // ───────────────────────────── Héros ─────────────────────────────

    /// <summary>Le héros entre sur une ruine pas encore fouillée : il y trouve du butin.</summary>
    private void VisitRuin(HexCoord cell)
    {
        if (!_ruins.Contains(cell) || !_exploredRuins.Add(cell))
        {
            return;
        }

        IReadOnlyDictionary<string, int> found = Loot.RollTable(_ruinDrops, _inventory, new SeededRandom(Seed ^ (cell.Q * 31) ^ (cell.R * 977)));
        string text = found.Count == 0
            ? "Des ruines anciennes, déjà pillées.\nIl ne reste rien."
            : "Tu fouilles des ruines anciennes.\nBUTIN : " + string.Join(", ", found.Select(f => $"{ItemName(f.Key)} ×{f.Value}"));
        Log.Info(LogCategory, $"Ruines fouillées en {cell} : {string.Join(", ", found.Select(f => $"{f.Key} x{f.Value}"))}.");
        Hud.Flash("RUINES", text, 2.6);
        SaveNow();
    }
}
