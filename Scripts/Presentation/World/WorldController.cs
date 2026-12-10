using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.Cameras;
using Isekai.Presentation.Combat;
using Isekai.Presentation.UI;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>
/// Scène d'exploration de la vertical slice : le héros marche case par case en temps réel,
/// les monstres flânent près de leur repaire, et un combat s'engage quand l'un d'eux repère
/// le héros (notes de conception §4, §8.1, §9).
/// </summary>
/// <remarks>
/// <para>
/// Les règles (chemins, perception, évitement, combat) viennent de <c>Isekai.Simulation</c> ;
/// ce contrôleur gère le temps réel et l'affichage. Le combat se joue sur place : on extrait
/// le terrain autour du point de contact et on confie la main à un <see cref="CombatController"/>.
/// </para>
/// <para>
/// Provisoire : l'état du monde (PV du héros, monstres vivants) vit ici. Il rejoindra le
/// « serveur local » de la simulation quand le monde en chunks et la sauvegarde arriveront.
/// </para>
/// </remarks>
public partial class WorldController : Node3D
{
    private const string LogCategory = "World";

    [Export]
    public HexGridView Grid { get; set; } = null!;

    [Export]
    public TacticalCamera CameraRig { get; set; } = null!;

    [Export]
    public Camera3D Camera { get; set; } = null!;

    [Export]
    public CombatHud Hud { get; set; } = null!;

    [Export]
    public HeroResource Hero { get; set; } = null!;

    [Export]
    public CombatRulesResource Rules { get; set; } = null!;

    [Export]
    public Godot.Collections.Array<MonsterSpawnResource> Spawns { get; set; } = new();

    [ExportGroup("Monde")]
    [Export(PropertyHint.Range, "4,40")]
    public int WorldRadius { get; set; } = 12;

    [Export]
    public int Seed { get; set; } = 1234;

    /// <summary>Vitesse de marche en exploration, en m/s (lente à pied, §4).</summary>
    [Export]
    public float WalkSpeed { get; set; } = 2.2f;

    /// <summary>Vitesse des monstres qui flânent, en m/s.</summary>
    [Export]
    public float MonsterWalkSpeed { get; set; } = 1.5f;

    /// <summary>Après une fuite, délai pendant lequel les monstres ne réengagent pas (secondes).</summary>
    [Export]
    public float EngageCooldown { get; set; } = 6f;

    private readonly List<WorldMonster> _monsters = new();
    private readonly SeededRandom _random = new(1);
    private HexMap _map = null!;
    private UnitView _heroView = null!;
    private HexCoord _heroCell;
    private HexCoord? _heroStepTarget;
    private List<HexCoord> _heroPath = new();
    private int _heroHp;
    private double _time;
    private double _engageAllowedAt;
    private CombatController? _combat;

    /// <summary>Un monstre présent dans le monde.</summary>
    private sealed class WorldMonster
    {
        public required MonsterResource Data { get; init; }

        public required UnitView View { get; init; }

        public required HexCoord Home { get; init; }

        public HexCoord Cell { get; set; }

        public int Hp { get; set; }

        public bool IsMoving { get; set; }

        public double NextThinkAt { get; set; }
    }

    public override void _Ready()
    {
        List<HexCoord> spawnCells = Spawns.Select(s => new HexCoord(s.Cell.X, s.Cell.Y)).ToList();
        _map = SandboxWorldGenerator.Generate(WorldRadius, Seed, spawnCells.Append(HexCoord.Zero).ToArray());
        Grid.Build(_map);

        _heroCell = HexCoord.Zero;
        _heroHp = Hero.MaxHp;
        _heroView = UnitView.Create(Hero.Visual!, "Hero");
        AddChild(_heroView);
        _heroView.GlobalPosition = Grid.CellToWorld(_heroCell);

        foreach (MonsterSpawnResource spawn in Spawns)
        {
            if (spawn.Monster?.Visual is null)
            {
                Log.Error(LogCategory, "Apparition de monstre incomplète (monstre ou apparence manquant).");
                continue;
            }

            var cell = new HexCoord(spawn.Cell.X, spawn.Cell.Y);
            UnitView view = UnitView.Create(spawn.Monster.Visual, spawn.Monster.Id);
            AddChild(view);
            view.GlobalPosition = Grid.CellToWorld(cell);
            view.FaceTowards(Grid.CellToWorld(_heroCell));
            _monsters.Add(new WorldMonster { Data = spawn.Monster, View = view, Home = cell, Cell = cell, Hp = spawn.Monster.MaxHp, NextThinkAt = 1.5 + _random.Next(0, 20) / 10.0 });
        }

        CameraRig.FollowTarget = _heroView;
        CameraRig.SnapTo(_heroView.GlobalPosition);
        RefreshExplorationHud();
        Log.Info(LogCategory, $"Zone prête : {_map.Count} cases, {_monsters.Count} monstres.");
    }

    public override void _Process(double delta)
    {
        _time += delta;
        if (_combat is not null)
        {
            return;
        }

        Grid.SetHighlight(Grid.PickCell(Camera, GetViewport().GetMousePosition()));

        foreach (WorldMonster monster in _monsters.ToList())
        {
            if (!monster.IsMoving && _time >= monster.NextThinkAt)
            {
                Think(monster);
            }
        }
    }

    public override void _UnhandledInput(InputEvent inputEvent)
    {
        if (_combat is not null)
        {
            return;
        }

        if (inputEvent is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
        {
            if (Grid.PickCell(Camera, GetViewport().GetMousePosition()) is { } cell)
            {
                WalkTo(cell);
            }

            GetViewport().SetInputAsHandled();
        }
        else if (inputEvent.IsActionPressed(InputActions.Cancel))
        {
            Game.Instance.Flow.ChangeState(GameStateId.MainMenu);
        }
    }

    // ───────────────────────────── Héros ─────────────────────────────

    /// <summary>Calcule un chemin vers la case et lance (ou réoriente) la marche.</summary>
    private void WalkTo(HexCoord destination)
    {
        // Si le héros est entre deux cases, le nouveau chemin part de la case qu'il va atteindre.
        HexCoord start = _heroStepTarget ?? _heroCell;
        HashSet<HexCoord> occupied = _monsters.Select(m => m.Cell).ToHashSet();
        List<HexCoord>? path = HexPathfinder.FindPath(_map, start, destination, occupied.Contains);
        if (path is null)
        {
            return;
        }

        _heroPath = path;
        CameraRig.FollowTarget = _heroView;
        if (_heroStepTarget is null)
        {
            HeroWalkLoop();
        }
    }

    /// <summary>Avance d'une case à la fois : à chaque case atteinte, les monstres peuvent réagir.</summary>
    private async void HeroWalkLoop()
    {
        while (_heroPath.Count > 0 && _combat is null)
        {
            HexCoord next = _heroPath[0];
            _heroPath.RemoveAt(0);
            if (_monsters.Any(m => m.Cell == next))
            {
                _heroPath.Clear();
                break;
            }

            _heroStepTarget = next;
            await _heroView.MoveAlong(new[] { Grid.CellToWorld(next) }, WalkSpeed);
            _heroCell = next;
            _heroStepTarget = null;

            if (TryEngage(heroHasInitiative: true))
            {
                return;
            }
        }

        _heroStepTarget = null;
    }

    // ───────────────────────────── Monstres ─────────────────────────────

    private void Think(WorldMonster monster)
    {
        monster.NextThinkAt = _time + 1.2 + _random.Next(0, 20) / 10.0;
        bool perceives = ExplorationAi.Perceives(_map, monster.Cell, _heroCell, monster.Data.PerceptionRange);

        if (perceives && ExplorationAi.Avoids(monster.Data.Level, Hero.Level, monster.Data.AvoidLevelGap))
        {
            if (ExplorationAi.PickAvoidStep(_map, monster.Cell, _heroCell, OccupiedCells(monster)) is { } away)
            {
                MoveMonster(monster, away);
            }

            return;
        }

        // Le monstre repère le héros arrêté : c'est lui qui a l'initiative.
        if (perceives && _heroStepTarget is null && TryEngage(heroHasInitiative: false))
        {
            return;
        }

        if (!perceives && _random.Next(0, 100) < 45 && ExplorationAi.PickWanderStep(_map, monster.Cell, monster.Home, monster.Data.WanderRadius, _random, OccupiedCells(monster)) is { } step)
        {
            MoveMonster(monster, step);
        }
    }

    private async void MoveMonster(WorldMonster monster, HexCoord cell)
    {
        monster.IsMoving = true;
        monster.Cell = cell; // la case est réservée dès le départ
        await monster.View.MoveAlong(new[] { Grid.CellToWorld(cell) }, MonsterWalkSpeed);
        monster.IsMoving = false;
    }

    private HashSet<HexCoord> OccupiedCells(WorldMonster except)
    {
        HashSet<HexCoord> cells = _monsters.Where(m => m != except).Select(m => m.Cell).ToHashSet();
        cells.Add(_heroStepTarget ?? _heroCell);
        return cells;
    }

    // ───────────────────────────── Combat ─────────────────────────────

    /// <summary>
    /// Engage le combat si un monstre repère le héros. Le terrain est l'extrait de la carte
    /// autour du point de contact ; les autres monstres assez proches s'y joignent (§8.1).
    /// </summary>
    private bool TryEngage(bool heroHasInitiative)
    {
        if (_combat is not null || _time < _engageAllowedAt)
        {
            return false;
        }

        WorldMonster? trigger = _monsters
            .Where(m => ExplorationAi.Perceives(_map, m.Cell, _heroCell, m.Data.PerceptionRange))
            .Where(m => !ExplorationAi.Avoids(m.Data.Level, Hero.Level, m.Data.AvoidLevelGap))
            .OrderBy(m => m.Cell.DistanceTo(_heroCell))
            .FirstOrDefault();
        if (trigger is null)
        {
            return false;
        }

        _heroPath.Clear();
        int radius = Rules.ArenaRadius;
        // Centre entre les deux, pour que chacun ait de la place autour de lui.
        HexCoord center = HexCoord.Round((_heroCell.Q + trigger.Cell.Q) / 2.0, (_heroCell.R + trigger.Cell.R) / 2.0);
        HexMap arena = _map.Extract(center, radius);
        List<WorldMonster> fighters = _monsters.Where(m => arena.IsWalkable(m.Cell) && m.Cell.DistanceTo(center) < radius).ToList();

        var cardData = new Dictionary<CardDefinition, CardResource>();
        var views = new Dictionary<Combatant, UnitView>();
        var combatRandom = new SeededRandom(Seed + (int)(_time * 1000));

        var hero = new Combatant(0, Hero.Name, "hero", Team.Players, Hero.Level, Hero.MaxHp, Hero.DecisionPoints, _heroCell, ToDeck(Hero.Deck, cardData), combatRandom, currentHp: _heroHp);
        views[hero] = _heroView;
        _heroView.SnapTo(Grid.CellToWorld(_heroCell));

        var monsters = new List<Combatant>();
        var byCombatant = new Dictionary<Combatant, WorldMonster>();
        int id = 1;
        foreach (WorldMonster monster in fighters)
        {
            var combatant = new Combatant(id++, monster.Data.Name, monster.Data.Id, Team.Monsters, monster.Data.Level, monster.Data.MaxHp, monster.Data.DecisionPoints, monster.Cell, ToDeck(monster.Data.Deck, cardData), combatRandom, monster.Data.ToAiProfile(), monster.Hp);
            monster.View.SnapTo(Grid.CellToWorld(monster.Cell));
            monster.IsMoving = false;
            views[combatant] = monster.View;
            monsters.Add(combatant);
            byCombatant[combatant] = monster;
        }

        // Initiative : celui qui a repéré l'autre joue en premier (§8.1).
        IEnumerable<Combatant> order = heroHasInitiative ? monsters.Prepend(hero) : monsters.Append(hero);
        var session = new CombatSession(arena, order, Rules.ToRules(), combatRandom);

        CameraRig.FollowTarget = null;
        CameraRig.FocusOn(Grid.CellToWorld(center));
        Log.Info(LogCategory, $"Combat engagé en {center} ({(heroHasInitiative ? "initiative du héros" : "embuscade")}).");

        _combat = new CombatController { Name = "Combat" };
        AddChild(_combat);
        _combat.Finished += finished => EndCombat(finished, hero, byCombatant);
        _combat.Begin(session, Grid, Camera, Hud, views, cardData);
        return true;
    }

    /// <summary>Applique le résultat du combat au monde.</summary>
    private void EndCombat(CombatSession session, Combatant hero, Dictionary<Combatant, WorldMonster> byCombatant)
    {
        _combat = null;
        _engageAllowedAt = _time + EngageCooldown;

        foreach ((Combatant combatant, WorldMonster monster) in byCombatant)
        {
            monster.Hp = combatant.Hp;
            if (!combatant.IsAlive || combatant.HasFled)
            {
                _monsters.Remove(monster);
                monster.View.QueueFree();
            }
            else
            {
                monster.Cell = combatant.Position;
                monster.NextThinkAt = _time + 2.0;
            }
        }

        if (session.Outcome == CombatOutcome.Defeat)
        {
            // Pénalité de mort à définir (§13) : pour l'instant, retour au départ, PV pleins.
            _heroHp = Hero.MaxHp;
            _heroCell = HexCoord.Zero;
            _heroView.QueueFree();
            _heroView = UnitView.Create(Hero.Visual!, "Hero");
            AddChild(_heroView);
            _heroView.GlobalPosition = Grid.CellToWorld(_heroCell);
        }
        else
        {
            _heroHp = hero.Hp;
            _heroCell = hero.Position;
            _heroView.Visible = true;
            _heroView.Scale = Vector3.One;
            _heroView.PlayIdle();
        }

        CameraRig.FollowTarget = _heroView;
        RefreshExplorationHud();
    }

    private void RefreshExplorationHud()
        => Hud.UpdateHero(Hero.Name, Hero.Level, _heroHp, Hero.MaxHp, 0, 0, $"DECK : {string.Join(", ", Hero.Deck.Select(c => c.Name))}");

    private static List<CardDefinition> ToDeck(IEnumerable<CardResource> cards, Dictionary<CardDefinition, CardResource> cardData)
    {
        var deck = new List<CardDefinition>();
        foreach (CardResource card in cards)
        {
            Register(card, cardData);
            deck.Add(card.ToDefinition());
        }

        return deck;
    }

    /// <summary>Retient la ressource de chaque carte (et des statuts qu'elle impose) pour retrouver ses animations.</summary>
    private static void Register(CardResource card, Dictionary<CardDefinition, CardResource> cardData)
    {
        cardData[card.ToDefinition()] = card;
        foreach (CardEffectResource effect in card.Effects)
        {
            if (effect is AddStatusCardEffectResource { StatusCard: { } status })
            {
                Register(status, cardData);
            }
        }
    }
}
