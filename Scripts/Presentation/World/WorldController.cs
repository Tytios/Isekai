using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.Cameras;
using Isekai.Presentation.Combat;
using Isekai.Presentation.UI;
using Isekai.Simulation.AI;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Saves;
using Isekai.Simulation.Town;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>
/// Scène d'exploration de la vertical slice : le héros marche en temps réel sur de grandes dalles
/// (librement au clavier, ou de dalle en dalle au clic),
/// les monstres flânent près de leur repaire, et un combat s'engage quand l'un d'eux repère
/// le héros (notes de conception §4, §8.1, §9).
/// </summary>
/// <remarks>
/// <para>
/// Les règles (chemins, perception, évitement, combat) viennent de <c>Isekai.Simulation</c> ;
/// ce contrôleur gère le temps réel et l'affichage. Le combat se joue sur une carte à part, en
/// petites cases, tirée de la dalle du héros, et on confie la main à un <see cref="CombatController"/>.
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
    public ProgressionRulesResource Progression { get; set; } = null!;

    [Export]
    public FatigueRulesResource Fatigue { get; set; } = null!;

    [Export]
    public Godot.Collections.Array<MonsterSpawnResource> Spawns { get; set; } = new();

    /// <summary>Portée de la vue du héros, en cases (brouillard de guerre, §5).</summary>
    [Export(PropertyHint.Range, "1,12")]
    public int VisionRadius { get; set; } = 3;

    /// <summary>Case du feu de camp, le lieu sûr (§7.1).</summary>
    [ExportGroup("Feu de camp")]
    [Export]
    public Vector2I CampCell { get; set; } = new(-2, 1);

    /// <summary>Rayon autour du feu où les monstres n'entrent pas et n'engagent pas le combat.</summary>
    [Export(PropertyHint.Range, "1,5")]
    public int CampSafeRadius { get; set; } = 1;

    [ExportGroup("Monde")]
    [Export(PropertyHint.Range, "4,40")]
    public int WorldRadius { get; set; } = 9;

    [Export]
    public int Seed { get; set; } = 1234;

    /// <summary>Vitesse de marche en exploration, en m/s (lente à pied, §4).</summary>
    [Export]
    public float WalkSpeed { get; set; } = 3.4f;

    /// <summary>Vitesse des monstres qui flânent, en m/s.</summary>
    [Export]
    public float MonsterWalkSpeed { get; set; } = 2.4f;

    /// <summary>Distance de la caméra en exploration : vue large sur les grandes dalles.</summary>
    [ExportGroup("Caméra et combat")]
    [Export]
    public float ExplorationZoom { get; set; } = 42f;

    /// <summary>Distance de la caméra en combat, sur les petites cases.</summary>
    [Export]
    public float CombatZoom { get; set; } = 18f;

    /// <summary>Couronne de décor (en petites cases) affichée autour de la zone de combat.</summary>
    [Export(PropertyHint.Range, "0,8")]
    public int ArenaDressing { get; set; } = 7;

    /// <summary>Après une fuite, durée (s) pendant laquelle les monstres traquent le héros.</summary>
    [Export]
    public float PursuitDuration { get; set; } = 25f;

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
    private List<CombatHud.CardGain> _lastCardGains = new();
    private HeroProgress _progress = null!;
    private Dictionary<string, CardResource> _cardsById = new();
    private CampMenu _campMenu = null!;
    private PauseMenu _pauseMenu = null!;
    private HexCoord _camp;
    private bool _openCampOnArrival;
    private int _levelUpHeal;
    private Stamina _stamina = null!;
    private FogOfWar _fog = null!;
    private HexGridView? _arenaGrid;
    private CampfireView _campfire = null!;
    private bool _keyboardWalking;

    /// <summary>Rayon (en m) autour du feu de camp que le héros ne traverse pas.</summary>
    private const float CampObstacleRadius = 3.5f;
    private readonly List<SkillDrop> _skillDrops = new();
    private readonly List<LootDrop> _lootDrops = new();
    private readonly Dictionary<string, ItemResource> _itemsById = new();
    private Inventory _inventory = new();
    private float? _dropChanceOverride;
    private readonly HashSet<string> _defeatedSpawns = new();
    private SaveService _saves = null!;
    private double _nextAutoSaveAt;

    /// <summary>Délai minimal (s) entre deux sauvegardes automatiques pendant la marche.</summary>
    private const double WalkAutoSaveInterval = 10.0;

    /// <summary>Un monstre présent dans le monde.</summary>
    private sealed class WorldMonster
    {
        public required MonsterResource Data { get; init; }

        public required UnitView View { get; init; }

        public required HexCoord Home { get; init; }

        /// <summary>Clé de l'apparition (type et repaire), pour la sauvegarde.</summary>
        public string SpawnKey => SaveCodec.SpawnKey(Data.Id, Home);

        public HexCoord Cell { get; set; }

        public int Hp { get; set; }

        public bool IsMoving { get; set; }

        public double NextThinkAt { get; set; }

        /// <summary>Pris dans un combat contre d'autres créatures du monde (le héros ne peut pas l'engager).</summary>
        public bool Busy { get; set; }

        /// <summary>Repaire d'une autre espèce vers lequel il rôde (incursion sur un territoire voisin).</summary>
        public HexCoord? ProwlTarget { get; set; }

        /// <summary>Fin de l.alerte (temps du monde) : le héros vient de le fuir, il le traque (§8.2).</summary>
        public double AlertUntil { get; set; }

        /// <summary>Niveaux en plus de ceux de l'espèce : éloignement du repaire et victoires (vétéran).</summary>
        public int LevelBonus { get; set; }

        /// <summary>Identifiant réseau (instantanés de la partie à deux).</summary>
        public int NetId { get; init; }

        /// <summary>Né d'une meute (directeur du monde) : pas de retour après sa mort, pas sauvegardé.</summary>
        public bool Offspring { get; init; }

        public int Level => Data.Level + LevelBonus;

        public int MaxHp => Veterans.ScaledHp(Data.MaxHp, LevelBonus);

        /// <summary>Clé du repaire pour la mémoire des vétérans.</summary>
        public string LairKey => $"{Home.Q},{Home.R}";

        /// <summary>Nom affiché, titre de vétéran compris.</summary>
        public string DisplayName { get; set; } = "";
    }

    public override void _Ready()
    {
        SetUpCoop();
        _camp = new HexCoord(CampCell.X, CampCell.Y);
        // Seuls le départ et le camp sont forcés en prairie : un monstre peut vivre en pleine forêt.
        SetUpChunks();
        _fog = new FogOfWar(_map);
        _stamina = new Stamina(Fatigue.ToRules());
        SetUpProgression();
        SetUpCamp();
        SetUpVillage();
        SetUpBag();

        _heroCell = HexCoord.Zero;
        _heroHp = MaxHeroHp;
        _saves = Game.Instance.Saves;
        LoadSave();
        RefreshChunks(force: true);
        ApplyTraining();
        SetUpVillagers();
        _heroView = UnitView.Create(Hero.Visual!, "Hero");
        AddChild(_heroView);
        ShowHeldItems();
        _heroView.GlobalPosition = Grid.CellToWorld(_heroCell);

        foreach (MonsterSpawnResource spawn in Spawns)
        {
            if (spawn.Monster?.Visual is null)
            {
                Log.Error(LogCategory, "Apparition de monstre incomplète (monstre ou apparence manquant).");
                continue;
            }

            var cell = new HexCoord(spawn.Cell.X, spawn.Cell.Y);
            _activeLairs[cell] = spawn.Monster;
            if (_defeatedSpawns.Contains(SaveCodec.SpawnKey(spawn.Monster.Id, cell)))
            {
                // Tué par le héros avant la sauvegarde : il reviendra plus tard (ses congénères repeuplent le repaire).
                _monsterRespawns.Add((spawn.Monster, cell, System.Math.Max(0, HeroKillRespawnDelay - _catchUpSeconds)));
                continue;
            }

            SpawnMonster(spawn.Monster, cell);
        }

        SetUpWorldLife();
        CatchUpDirector();

        CameraRig.FollowTarget = _heroView;
        CameraRig.SnapTo(_heroView.GlobalPosition);
        CameraRig.ZoomTo(ExplorationZoom);
        RefreshFog(force: true);
        RefreshExplorationHud();
        Log.Info(LogCategory, $"Zone prête : {_map.Count} cases, {_monsters.Count} monstres.");
        ApplyDevOptions();
    }

    public override void _Process(double delta)
    {
        _time += delta;
        if (InHamlet)
        {
            // Pendant la visite du hameau, le monde est figé ; l'heure et les habitants continuent.
            ThinkVillagers();
            return;
        }

        if (_combat is not null || _campMenu.IsOpen || _villageMenu.IsOpen || _bagMenu.IsOpen || _pauseMenu.IsOpen)
        {
            return;
        }

        MoveWithKeyboard((float)delta);
        Grid.SetHighlight(Grid.PickCell(Camera, GetViewport().GetMousePosition()));

        // En invité, le monde est simulé par l'hôte : on n'affiche que ses instantanés.
        if (!IsGuest)
        {
            foreach (WorldMonster monster in _monsters.ToList())
            {
                if (!monster.IsMoving && !monster.Busy && _time >= monster.NextThinkAt)
                {
                    Think(monster);
                }
            }

            ThinkWorldLife();
            ThinkDirector();
        }

        ThinkCoop();
        ThinkVillagers();
    }

    public override void _UnhandledInput(InputEvent inputEvent)
    {
        if (_combat is not null || _campMenu.IsOpen || _villageMenu.IsOpen || _bagMenu.IsOpen)
        {
            return;
        }

        if (!InHamlet && inputEvent is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
        {
            if (Grid.PickCell(Camera, GetViewport().GetMousePosition()) is { } cell)
            {
                if (cell == _camp)
                {
                    GoToCamp();
                }
                else if (PartyAt(cell) is { } party)
                {
                    GreetParty(party);
                }
                else if (InVillage(cell))
                {
                    GoToVillage();
                }
                else
                {
                    _openCampOnArrival = false;
                    _openVillageOnArrival = false;
                    WalkTo(cell);
                }
            }

            GetViewport().SetInputAsHandled();
        }
        else if (inputEvent.IsActionPressed(InputActions.Bag))
        {
            OpenBag();
            GetViewport().SetInputAsHandled();
        }
        else if (inputEvent.IsActionPressed(InputActions.Deck))
        {
            OpenDeck();
            GetViewport().SetInputAsHandled();
        }
        else if (inputEvent.IsActionPressed(InputActions.Cancel))
        {
            _pauseMenu.Open();
            GetViewport().SetInputAsHandled();
        }
    }

    // ───────────────────────────── Héros ─────────────────────────────

    /// <summary>Calcule un chemin vers la case et lance (ou réoriente) la marche.</summary>
    private void WalkTo(HexCoord destination)
    {
        // Si le héros est entre deux cases, le nouveau chemin part de la case qu'il va atteindre.
        HexCoord start = _heroStepTarget ?? _heroCell;
        // On contourne les monstres, sauf celui qu'on vise : marcher sur sa dalle, c'est l'attaquer.
        HashSet<HexCoord> occupied = _monsters.Select(m => m.Cell).Concat(PartyCells()).Append(_camp).Concat(_villageBuildingCells).Where(c => c != destination || c == _camp).ToHashSet();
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

            _heroStepTarget = next;
            // Fatigue moyenne : la marche ralentit (§7.8).
            await _heroView.MoveAlong(new[] { Grid.CellToWorld(next) }, WalkSpeed * _stamina.WalkSpeedMultiplier);
            _heroCell = next;
            _heroStepTarget = null;
            RefreshFog();
            VisitRuin(next);
            NoteVillageEntry(next);
            SaveIfDue();
            if (_stamina.WalkStep())
            {
                RefreshExplorationHud();
            }

            if (TryAttack() || TryEngage(heroHasInitiative: true))
            {
                return;
            }
        }

        _heroStepTarget = null;
        if (_openCampOnArrival && _combat is null && _heroCell.DistanceTo(_camp) <= 1)
        {
            OpenCamp();
        }
        else if (_openVillageOnArrival && _combat is null && InVillage(_heroCell))
        {
            EnterHamlet();
        }
    }

    /// <summary>
    /// Déplacement libre au clavier (ZQSD), relatif à la caméra. Sur les grandes dalles, le
    /// héros n'est pas aimanté au centre des cases : la case où il se trouve est celle qui compte
    /// pour les règles (perception, brouillard, fatigue, combat). L'eau, le bord du monde et le feu
    /// de camp arrêtent la marche ; contre un obstacle, il glisse le long.
    /// </summary>
    private void MoveWithKeyboard(float delta)
    {
        Vector2 input = Input.GetVector(InputActions.MoveLeft, InputActions.MoveRight, InputActions.MoveForward, InputActions.MoveBack);
        if (input == Vector2.Zero)
        {
            if (_keyboardWalking)
            {
                _keyboardWalking = false;
                _heroView.PlayIdle();
            }

            return;
        }

        // Un clic de marche en cours : le clavier reprend la main une fois le pas fini.
        _heroPath.Clear();
        _openCampOnArrival = false;
        _openVillageOnArrival = false;
        if (_heroStepTarget is not null)
        {
            return;
        }

        Vector3 direction = new Vector3(input.X, 0f, input.Y).Rotated(Vector3.Up, CameraRig.Yaw);
        float speed = WalkSpeed * _stamina.WalkSpeedMultiplier;
        Vector3 from = _heroView.GlobalPosition;
        Vector3 step = direction * speed * delta;

        // Essai direct, puis glissement sur un seul axe si un obstacle barre la route.
        Vector3? to = new[] { from + step, from + new Vector3(step.X, 0f, 0f), from + new Vector3(0f, 0f, step.Z) }
            .Cast<Vector3?>()
            .FirstOrDefault(p => CanStandAt(p!.Value));
        if (to is not { } target)
        {
            return;
        }

        if (!_keyboardWalking)
        {
            _keyboardWalking = true;
            _heroView.PlayWalk();
        }

        _heroView.FaceTowards(from + direction);
        _heroView.GlobalPosition = target;
        CameraRig.FollowTarget = _heroView;

        HexCoord cell = Grid.WorldToCell(target);
        if (cell != _heroCell)
        {
            EnterCell(cell);
        }
    }

    /// <summary>Le héros peut-il se tenir à ce point du monde ?</summary>
    private bool CanStandAt(Vector3 point)
    {
        HexCoord cell = Grid.WorldToCell(point);
        if (!_map.IsWalkable(cell))
        {
            return false;
        }

        // Le feu de camp et sa tente occupent le centre de leur dalle.
        Vector3 fire = Grid.CellToWorld(_camp);
        return new Vector2(point.X - fire.X, point.Z - fire.Z).Length() > CampObstacleRadius && ClearOfBuildings(point);
    }

    /// <summary>Le héros entre sur une nouvelle dalle (au clavier) : mêmes règles qu'un pas cliqué.</summary>
    private void EnterCell(HexCoord cell)
    {
        _heroCell = cell;
        RefreshFog();
        VisitRuin(cell);
        NoteVillageEntry(cell);
        SaveIfDue();
        if (_stamina.WalkStep())
        {
            RefreshExplorationHud();
        }

        if (TryAttack() || TryEngage(heroHasInitiative: true))
        {
            _keyboardWalking = false;
        }
    }

    // ───────────────────────────── Feu de camp ─────────────────────────────

    private int MaxHeroHp => Hero.MaxHp + _progress.BonusHp;

    // ───────────────────────────── Sauvegarde ─────────────────────────────

    /// <summary>Reprend la partie choisie au menu (sinon : nouvelle partie, rien à faire).</summary>
    private void LoadSave()
    {
        if (_saves.TakePendingLoad() is not { } save)
        {
            return;
        }

        _progress = SaveCodec.Restore(Progression.ToRules(), save.Hero);
        LoadEquipment(save.Hero);
        _stamina = new Stamina(Fatigue.ToRules(), save.Hero.Stamina);
        _training = new Training(save.Hero.Training);
        _memory = new MonsterMemory(save.World.MonsterLessons);
        _veterans = new Veterans(save.World.Veterans);
        _market = new Market(save.World.Market);
        _deadParties.UnionWith(save.World.DeadParties);
        _recruited.AddRange(save.World.RecruitedParties);
        _heroHp = System.Math.Clamp(save.Hero.Hp, 1, MaxHeroHp);
        // Le monde peut changer entre deux versions : une dalle devenue impraticable renvoie au départ.
        _heroCell = IsLand(save.Hero.Cell) && save.Hero.Cell != _camp ? save.Hero.Cell : HexCoord.Zero;
        _defeatedSpawns.UnionWith(save.World.DefeatedSpawns);
        _inventory = new Inventory(save.Hero.Items);
        _exploredRuins.UnionWith(save.World.ExploredRuins.Select(ParseCell).OfType<HexCoord>());
        LoadVillageSave(save);
        // Campement établi ailleurs avec un kit (§7.1).
        if (save.World.CampQ is { } campQ && save.World.CampR is { } campR && IsLand(new HexCoord(campQ, campR)))
        {
            _camp = new HexCoord(campQ, campR);
            _campfire.GlobalPosition = Grid.CellToWorld(_camp);
        }
        Log.Info(LogCategory, $"Partie reprise : niveau {_progress.Level}, {_progress.Collection.Count} cartes, {_defeatedSpawns.Count} monstre(s) vaincu(s).");
    }

    /// <summary>
    /// Sauvegarde automatique (après un combat, au camp, en marchant, en quittant). Pendant un
    /// combat, c'est l'état d'avant le combat qui est écrit : quitter en plein combat revient à fuir.
    /// </summary>
    private void SaveNow()
    {
        if (_progress is null || !_saves.IsActive)
        {
            return;
        }

        _nextAutoSaveAt = _time + WalkAutoSaveInterval;
        _saves.Write(new SaveGame
        {
            Hero = SaveCodec.Capture(_progress, _heroHp, _stamina.Current, _heroCell, _inventory, _purse.Gold, _loadout) with { Training = _training.Learned.Order().ToList() },
            World = new WorldSave
            {
                DefeatedSpawns = _defeatedSpawns.Order().ToList(),
                ExploredRuins = _exploredRuins.Select(c => $"{c.Q},{c.R}").Order().ToList(),
                PlaySeconds = PlaySeconds,
                MonsterLessons = _memory.Lessons.ToDictionary(kv => kv.Key, kv => kv.Value),
                Veterans = _veterans.Records.ToDictionary(kv => kv.Key, kv => kv.Value),
                Market = _market.Surplus.ToDictionary(kv => kv.Key, kv => kv.Value),
                DeadParties = _deadParties.Order().ToList(),
                RecruitedParties = _recruited.ToList(),
                CampQ = _camp.Q,
                CampR = _camp.R,
            },
            Guild = _guild.Capture(),
        });
    }

    /// <summary>En marchant : une sauvegarde au plus toutes les <see cref="WalkAutoSaveInterval"/> secondes.</summary>
    private void SaveIfDue()
    {
        if (_time >= _nextAutoSaveAt)
        {
            SaveNow();
        }
    }

    public override void _ExitTree() => SaveNow();

    /// <summary>Progression du héros : cartes de l'arme (et leurs évolutions), deck de départ.</summary>
    private void SetUpProgression()
    {
        SetUpEquipment();
        _progress = new HeroProgress(Progression.ToRules(), Hero.Level, Hero.Weapons.SelectMany(w => w.Cards).Select(c => c.Id), Hero.Deck.Select(c => c.Id));

        // Cartes de compétence rares que lâchent les monstres de la zone (§7.1).
        foreach (MonsterResource monster in Spawns.Select(s => s.Monster).OfType<MonsterResource>().Distinct())
        {
            if (monster.SkillCard is { } skill)
            {
                foreach (CardResource card in skill.WithEvolutions())
                {
                    _cardsById[card.Id] = card;
                }

                _skillDrops.Add(new SkillDrop(monster.Id, skill.Id, monster.SkillDropChance));
            }

            // Butin ordinaire (peau, croc, gelée…).
            foreach (LootEntryResource entry in monster.Loot)
            {
                if (entry.Item is { } item)
                {
                    _itemsById[item.Id] = item;
                    _lootDrops.Add(new LootDrop(monster.Id, item.Id, entry.Chance, entry.Min, entry.Max));
                }
            }
        }
    }

    private void SetUpCamp()
    {
        // Le camp occupe une grande dalle : on l'agrandit pour qu'il se voie de loin.
        _campfire = CampfireView.Create();
        _campfire.Scale *= 2f;
        AddChild(_campfire);
        _campfire.GlobalPosition = Grid.CellToWorld(_camp);

        // Menu de pause (Échap en exploration).
        _pauseMenu = new PauseMenu { Name = "PauseMenu" };
        AddChild(_pauseMenu);
        _pauseMenu.MainMenuRequested += () => Game.Instance.Flow.ChangeState(GameStateId.MainMenu);

        _campMenu = new CampMenu { Name = "CampMenu" };
        AddChild(_campMenu);
        _campMenu.Closed += () =>
        {
            Log.Info(LogCategory, $"Départ du camp, deck : {string.Join(", ", _progress.Deck)}.");
            RefreshExplorationHud();
            SaveNow();
        };
    }

    /// <summary>Marche jusqu'à côté du feu, puis ouvre le camp.</summary>
    private void GoToCamp()
    {
        if (_heroStepTarget is null && _heroCell.DistanceTo(_camp) <= 1)
        {
            OpenCamp();
            return;
        }

        HexCoord? spot = _camp.Neighbors()
            .Where(c => _map.IsWalkable(c) && _monsters.All(m => m.Cell != c))
            .OrderBy(c => c.DistanceTo(_heroStepTarget ?? _heroCell))
            .Cast<HexCoord?>()
            .FirstOrDefault();
        if (spot is { } target)
        {
            _openCampOnArrival = true;
            WalkTo(target);
        }
    }

    /// <summary>Écran Deck (touche C) : les cartes, leur niveau et leur XP, en consultation (§7.12).</summary>
    private void OpenDeck()
    {
        _heroPath.Clear();
        _campMenu.Open(_progress, _cardsById, () => (_heroHp, MaxHeroHp), _stamina, () => null, _inventory, _itemsById, CanAddToDeck, readOnly: true);
    }

    private void OpenCamp()
    {
        PruneDeck();
        _openCampOnArrival = false;
        _heroView.FaceTowards(Grid.CellToWorld(_camp));
        _campMenu.Open(_progress, _cardsById, () => (_heroHp, MaxHeroHp), _stamina, RestAtCamp, _inventory, _itemsById, CanAddToDeck);
    }

    /// <summary>
    /// Options de développement : « --card-xp=N » donne N XP à chaque carte (pour tester les
    /// évolutions), « --stamina=N » fixe l'endurance (tester la fatigue), « --camp » ouvre le feu
    /// de camp dès le départ (captures d'écran).
    /// </summary>
    private void ApplyDevOptions()
    {
        string[] args = OS.GetCmdlineUserArgs();
        if (args.FirstOrDefault(a => a.StartsWith("--card-xp=", System.StringComparison.Ordinal)) is { } xpArg
            && int.TryParse(xpArg["--card-xp=".Length..], out int xp))
        {
            _progress.Apply(new CombatRewards(0, _progress.Collection.ToDictionary(id => id, _ => new CardReward(xp, 0))));
            RefreshExplorationHud();
        }

        if (args.FirstOrDefault(a => a.StartsWith("--stamina=", System.StringComparison.Ordinal)) is { } staminaArg
            && int.TryParse(staminaArg["--stamina=".Length..], out int stamina))
        {
            _stamina.Spend(_stamina.Current - stamina);
            RefreshExplorationHud();
        }

        // « --drop-chance=1 » : chaque monstre tué lâche sa carte de compétence (tests).
        if (args.FirstOrDefault(a => a.StartsWith("--drop-chance=", System.StringComparison.Ordinal)) is { } dropArg
            && float.TryParse(dropArg["--drop-chance=".Length..], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float dropChance))
        {
            _dropChanceOverride = dropChance;
        }

        // « --hold=move_back » : maintient une touche d'action (tester le déplacement au clavier).
        foreach (string held in args.Where(a => a.StartsWith("--hold=", System.StringComparison.Ordinal)))
        {
            Input.ActionPress(held["--hold=".Length..]);
        }

        // « --give-loot » : un exemplaire de chaque objet de butin de la zone (tester le sac).
        if (args.Contains("--give-loot"))
        {
            foreach (string itemId in _itemsById.Keys)
            {
                _inventory.Add(itemId, 1);
            }
        }

        // « --equip=arme1,arme2 » : donne et porte ces armes (tests de l'équipement).
        if (args.FirstOrDefault(a => a.StartsWith("--equip=", System.StringComparison.Ordinal)) is { } equip)
        {
            foreach (string weaponId in equip["--equip=".Length..].Split(','))
            {
                if (_weaponsById.TryGetValue(weaponId, out WeaponResource? weapon) && _loadout.Acquire(weaponId))
                {
                    foreach (CardResource card in weapon.Cards)
                    {
                        _progress.TryAddToCollection(card.Id);
                    }
                }

                _loadout.Equip(weaponId);
            }

            // Deck refait avec les cartes de l'équipement porté.
            var deck = new List<string>();
            foreach (string id in _progress.Collection.Where(id => _loadout.CanAddToDeck(FamilyOf(id), deck.Select(FamilyOf))).Reverse())
            {
                if (deck.Count < _progress.DeckSlots && _loadout.CanAddToDeck(FamilyOf(id), deck.Select(FamilyOf)))
                {
                    deck.Add(id);
                }
            }

            _progress.TrySetDeck(deck);
            RefreshExplorationHud();

            ShowHeldItems();
        }

        // « --bag » : ouvre le sac (captures d'écran).
        if (args.Contains("--bag"))
        {
            Callable.From(OpenBag).CallDeferred();
        }

        if (args.Contains("--camp"))
        {
            Callable.From(OpenCamp).CallDeferred();
        }

        if (args.Contains("--deck"))
        {
            Callable.From(OpenDeck).CallDeferred();
        }

        // « --gold=N » : remplit la bourse ; « --village » ouvre la fenêtre du village (captures d'écran).
        if (args.FirstOrDefault(a => a.StartsWith("--gold=", System.StringComparison.Ordinal)) is { } goldArg
            && int.TryParse(goldArg["--gold=".Length..], out int gold))
        {
            _purse.Earn(gold);
            RefreshExplorationHud();
        }

        // « --village=1 » ouvre directement l'onglet du marchand (2 : l'auberge).
        if (args.FirstOrDefault(a => a == "--village" || a.StartsWith("--village=", System.StringComparison.Ordinal)) is { } villageArg && Village is not null)
        {
            int? tab = int.TryParse(villageArg.Split('=').ElementAtOrDefault(1), out int index) ? index : null;
            Callable.From(() => _villageMenu.Open(this, tab)).CallDeferred();
        }

        // « --hamlet » : entre directement dans le hameau visitable ; « --hamlet=x,z » y place le
        // héros à ce point du hameau (captures d'écran).
        if (args.FirstOrDefault(a => a == "--hamlet" || a.StartsWith("--hamlet=", System.StringComparison.Ordinal)) is { } hamletArg && Village is not null)
        {
            _heroCell = _village;
            _heroView.GlobalPosition = Grid.CellToWorld(_village);
            string[] at = hamletArg.Split('=').ElementAtOrDefault(1)?.Split(',') ?? System.Array.Empty<string>();
            Callable.From(() =>
            {
                EnterHamlet();
                if (_hamlet is not null && at.Length == 2 && float.TryParse(at[0], System.Globalization.CultureInfo.InvariantCulture, out float x) && float.TryParse(at[1], System.Globalization.CultureInfo.InvariantCulture, out float z))
                {
                    _heroView.SnapTo(_hamlet.ToGlobal(new Vector3(x, 0f, z)));
                    CameraRig.SnapTo(_heroView.GlobalPosition);
                }
            }).CallDeferred();
        }

        // « --at-village » : place le héros sur la place du village (captures d'écran).
        if (args.Contains("--at-village") && Village is not null)
        {
            _heroCell = _village;
            _heroView.GlobalPosition = Grid.CellToWorld(_village);
            CameraRig.SnapTo(_heroView.GlobalPosition);
            RefreshFog();
        }

        // « --goto=q,r » : place le héros sur cette dalle, même loin (test du monde en chunks).
        if (args.FirstOrDefault(a => a.StartsWith("--goto=", System.StringComparison.Ordinal)) is { } go
            && ParseCell(go["--goto=".Length..]) is { } far && IsLand(far))
        {
            _heroCell = far;
            RefreshChunks();
            _heroView.GlobalPosition = Grid.CellToWorld(far);
            CameraRig.SnapTo(_heroView.GlobalPosition);
            RefreshFog(force: true);
        }

        // « --near=monstre » : place le héros à 3 dalles du repaire de ce monstre (tests).
        if (args.FirstOrDefault(a => a.StartsWith("--near=", System.StringComparison.Ordinal)) is { } near
            && _monsters.FirstOrDefault(m => m.Data.Id == near["--near=".Length..]) is { } target
            && HexCoord.Ring(target.Home, 3).Where(_map.IsWalkable).OrderBy(c => c.DistanceTo(HexCoord.Zero)).Cast<HexCoord?>().FirstOrDefault() is { } spot)
        {
            _heroCell = spot;
            _heroView.GlobalPosition = Grid.CellToWorld(spot);
            CameraRig.SnapTo(_heroView.GlobalPosition);
            RefreshFog();
        }

        // « --escort » : le premier groupe d'aventuriers escorte le héros, posé à côté de lui (tests).
        if (args.Contains("--escort") && _parties.FirstOrDefault() is { } escort)
        {
            escort.EscortUntil = _time + EscortDuration;
            escort.Cell = _heroCell.Neighbors().First(c => _map.IsWalkable(c) && PartyAt(c) is null && _monsters.All(m => m.Cell != c));
            foreach (PartyMember member in escort.Members)
            {
                member.View.SnapTo(Grid.CellToWorld(escort.Cell) + member.Offset);
            }
        }

        // « --fight » (avec --near) : engage tout de suite ce monstre (captures du combat).
        if (args.Contains("--fight") && args.FirstOrDefault(a => a.StartsWith("--near=", System.StringComparison.Ordinal)) is { } prey
            && _monsters.FirstOrDefault(m => m.Data.Id == prey["--near=".Length..]) is { } foe)
        {
            Callable.From(() => TryEngage(heroHasInitiative: true, target: foe)).CallDeferred();
        }

        // « --pause » : ouvre le menu de pause (captures d'écran).
        if (args.Contains("--pause"))
        {
            Callable.From(_pauseMenu.Open).CallDeferred();
        }
        else if (args.Contains("--pause=options"))
        {
            Callable.From(_pauseMenu.OpenOptions).CallDeferred();
        }
    }

    /// <summary>Le héros est dans un lieu sûr, camp ou village (§7.1 : hors de portée des monstres).</summary>
    private bool InCampZone(HexCoord cell) => cell.DistanceTo(_camp) <= CampSafeRadius || InVillage(cell);

    // ───────────────────────────── Monstres ─────────────────────────────

    private void Think(WorldMonster monster)
    {
        monster.NextThinkAt = _time + 1.2 + _random.Next(0, 20) / 10.0;
        bool alerted = _time < monster.AlertUntil;
        bool perceives = ExplorationAi.Perceives(_map, monster.Cell, _heroCell, ExplorationAi.PerceptionRange(monster.Data.PerceptionRange, alerted));

        // Le héros vient de le fuir (§8.2) : il le traque, même sans le voir, tant que l'alerte dure.
        if (ExplorationAi.Pursues(monster.Cell, _heroCell, alerted) && !InCampZone(_heroCell)
            && !(perceives && _heroStepTarget is null)
            && WorldLife.StepToward(_map, monster.Cell, _heroCell, OccupiedCells(monster)) is { } chase)
        {
            monster.NextThinkAt = _time + 0.6;
            MoveMonster(monster, chase);
            return;
        }

        // Gros monstre territorial (§9) : tout intrus vu dans son domaine est attaqué, quel que soit
        // son niveau, même s'il marche.
        if (perceives && ExplorationAi.Defends(monster.Home, _heroCell, monster.Data.TerritoryRadius) && !InCampZone(_heroCell))
        {
            if (monster.Cell.DistanceTo(_heroCell) > 1 && WorldLife.StepToward(_map, monster.Cell, _heroCell, OccupiedCells(monster)) is { } rush)
            {
                monster.NextThinkAt = _time + 0.5;
                MoveMonster(monster, rush);
            }
            else
            {
                TryEngage(heroHasInitiative: false);
            }

            return;
        }

        if (perceives && ExplorationAi.Avoids(monster.Level, _progress.Level, monster.Data.AvoidLevelGap))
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

        // Vie du monde (WorldController.Life.cs) : querelle de territoire, incursion, retour au repaire.
        if (!perceives && ThinkTerritory(monster))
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
        // Visible pendant le pas si le héros voit la case de départ ou d'arrivée.
        monster.View.Visible = _fog.IsVisible(monster.Cell) || _fog.IsVisible(cell);
        monster.Cell = cell; // la case est réservée dès le départ
        await monster.View.MoveAlong(new[] { Grid.CellToWorld(cell) }, MonsterWalkSpeed);
        monster.IsMoving = false;
        if (_combat is null)
        {
            monster.View.Visible = _fog.IsVisible(cell);
        }
    }

    /// <summary>
    /// Recalcule ce que voit le héros et met à jour le brouillard et les monstres : un monstre
    /// n'est affiché que sur une case visible (une case explorée montre le terrain, pas qui s'y trouve).
    /// </summary>
    private void RefreshFog(bool force = false)
    {
        bool moved = RefreshChunks();
        if (_fog.Update(_heroCell, VisionRadius) || force || moved)
        {
            Grid.SetFog(_fog);
        }

        foreach (WorldMonster monster in _monsters)
        {
            monster.View.Visible = _fog.IsVisible(monster.Cell);
        }

        RefreshWorldLifeVisibility();
        SendGuestPosition();
    }

    private HashSet<HexCoord> OccupiedCells(WorldMonster except)
    {
        HashSet<HexCoord> cells = _monsters.Where(m => m != except).Select(m => m.Cell).ToHashSet();
        cells.UnionWith(PartyCells());
        cells.Add(_heroStepTarget ?? _heroCell);
        // Les monstres n'entrent ni dans la zone du camp, ni dans le village.
        cells.UnionWith(HexCoord.Range(_camp, CampSafeRadius));
        cells.UnionWith(VillageCells());
        return cells;
    }

    // ───────────────────────────── Combat ─────────────────────────────

    /// <summary>
    /// Engage le combat si un monstre repère le héros (§8.1). Le combat se joue sur une carte à
    /// part, en petites cases, tirée de la grande dalle où se trouve le héros : une dalle de
    /// forêt donne un combat entre les arbres. Les monstres voisins du déclencheur (une meute)
    /// s'y joignent.
    /// </summary>
    /// <param name="heroHasInitiative">Le héros a repéré l'autre en premier (il joue d'abord).</param>
    /// <param name="target">Monstre que le héros attaque de lui-même (sinon : celui qui le repère).</param>
    private bool TryEngage(bool heroHasInitiative, WorldMonster? target = null)
    {
        if (IsGuest)
        {
            return false;
        }

        // Le délai après une fuite ne retient que les monstres : le héros peut attaquer quand il veut.
        if (_combat is not null || _campMenu.IsOpen || _villageMenu.IsOpen || _bagMenu.IsOpen || (target is null && _time < _engageAllowedAt) || InCampZone(_heroStepTarget ?? _heroCell))
        {
            return false;
        }

        bool Hostile(WorldMonster m) => !m.Busy && !ExplorationAi.Avoids(m.Level, _progress.Level, m.Data.AvoidLevelGap);
        WorldMonster? trigger = target ?? _monsters
            .Where(m => ExplorationAi.Perceives(_map, m.Cell, _heroCell, ExplorationAi.PerceptionRange(m.Data.PerceptionRange, _time < m.AlertUntil)))
            .Where(Hostile)
            .OrderBy(m => m.Cell.DistanceTo(_heroCell))
            .FirstOrDefault();
        if (trigger is null)
        {
            return false;
        }

        _heroPath.Clear();
        if (heroHasInitiative && !_stamina.CanEngage)
        {
            // Épuisement total (§7.8) : le héros ne peut plus engager le combat lui-même. Le
            // monstre l'attaque, et c'est donc lui qui a l'initiative.
            heroHasInitiative = false;
        }

        // Le déclencheur, et les monstres hostiles collés à lui ou au héros (une meute chasse ensemble).
        List<WorldMonster> fighters = _monsters
            .Where(m => m == trigger || (Hostile(m) && (m.Cell.DistanceTo(trigger.Cell) <= 1 || m.Cell.DistanceTo(_heroCell) <= 1)))
            .OrderBy(m => m == trigger ? 0 : 1)
            .ThenBy(m => m.Cell.DistanceTo(trigger.Cell))
            .ToList();

        // Carte du combat : face à face dans la direction où se trouvait le monstre.
        int radius = Rules.ArenaRadius;
        HexDirection direction = CombatArenaGenerator.DirectionBetween(_heroCell, trigger.Cell);
        (HexCoord heroStart, HexCoord monsterStart) = CombatArenaGenerator.StartCells(direction, _heroCell.DistanceTo(trigger.Cell), radius);
        List<HexCoord> monsterStarts = CombatArenaGenerator.GroupCells(monsterStart, heroStart, fighters.Count, radius);
        List<WorldParty> joining = JoiningParties();
        List<HexCoord> allyStarts = CombatArenaGenerator.GroupCells(heroStart, monsterStart, joining.Sum(p => p.Members.Count) + 1, radius).Skip(1).ToList();
        var neighbors = Enumerable.Range(0, 6)
            .Select(i => _map.TryGet(_heroCell.Neighbor((HexDirection)i), out HexCell cell) ? cell : (HexCell?)null)
            .ToList();
        int arenaSeed = Seed ^ (_heroCell.Q * 7919) ^ (_heroCell.R * 104729) ^ (int)(_time * 1000);
        HexMap display = CombatArenaGenerator.Generate(_map[_heroCell], neighbors, radius, radius + ArenaDressing, arenaSeed, monsterStarts.Prepend(heroStart).Concat(allyStarts).ToList());
        HexMap arena = display.Extract(HexCoord.Zero, radius);

        var cardData = new Dictionary<CardDefinition, CardResource>();
        var views = new Dictionary<Combatant, UnitView>();
        var combatRandom = new SeededRandom(arenaSeed);

        // Fatigue moyenne : moins de PD ; fatigue forte : cartes Épuisement dans le deck (§7.8).
        int decisionPoints = System.Math.Max(1, Hero.DecisionPoints + _progress.Rules.BonusDecisionPoints(_progress.Level) - _stamina.DecisionPointPenalty);
        List<ComboResource> combos = HeroCombos();
        var hero = new Combatant(0, Hero.Name, "hero", Team.Players, _progress.Level, MaxHeroHp, decisionPoints, heroStart, HeroDeck(cardData), combatRandom, currentHp: _heroHp) { KeptDecisionPoints = KeptDecisionPoints, Combos = combos.Select(c => c.ToDefinition()).ToArray() };
        views[hero] = _heroView;

        var monsters = new List<Combatant>();
        var byCombatant = new Dictionary<Combatant, WorldMonster>();
        var portraits = new Dictionary<Combatant, Texture2D>();
        // Une meute a un chef : s'il tombe, le moral des autres s'effondre (§9).
        int? leader = PackLeader.Pick(fighters.Select(m => (m.Data.Id, m.Level, m.MaxHp, m.Data.ToAiProfile().PackTactics)).ToList());
        int id = 1;
        foreach ((WorldMonster monster, HexCoord start) in fighters.Zip(monsterStarts))
        {
            bool isLeader = leader == id - 1;
            var combatant = new Combatant(id++, isLeader ? $"{monster.DisplayName} (chef)" : monster.DisplayName, monster.Data.Id, Team.Monsters, monster.Level, monster.MaxHp, monster.Data.DecisionPoints, start, ToDeck(monster.Data.Deck, cardData), combatRandom, _memory.Apply(monster.Data.Id, monster.Data.ToAiProfile()), monster.Hp) { IsLeader = isLeader };
            monster.IsMoving = false;
            views[combatant] = monster.View;
            if (monster.Data.Portrait is { } portrait)
            {
                portraits[combatant] = portrait;
            }

            monsters.Add(combatant);
            byCombatant[combatant] = monster;
        }

        // Groupes d'aventuriers proches ou engagés : ils jouent juste après le héros (§10).
        var allies = AddAllies(joining, heroStart, monsterStart, radius, cardData, views, portraits);

        // Initiative : celui qui a repéré l'autre joue en premier (§8.1).
        IEnumerable<Combatant> order = heroHasInitiative ? monsters.Prepend(hero) : monsters.Append(hero);
        order = order.SelectMany(c => c == hero ? allies.Select(a => a.Combatant).Prepend(hero) : new[] { c });
        var session = new CombatSession(arena, order, Rules.ToRules(), combatRandom);
        // Mémoire des monstres (§9) : un coup préparé qui touche est une leçon pour l'espèce.
        var lessons = new List<string>();
        System.IDisposable memoryWatch = _memory.Watch(session, species => lessons.Add(species));

        ShowArena(display, radius, views);
        Log.Info(LogCategory, $"Combat engagé dans la dalle {_heroCell} ({_map[_heroCell].Feature}, {fighters.Count} monstre(s), {(heroHasInitiative ? "initiative du héros" : "embuscade")}).");

        _combat = new CombatController { Name = "Combat" };
        AddChild(_combat);
        _combat.Finished += finished =>
        {
            memoryWatch.Dispose();
            ReturnAllies(allies, finished);
            EndCombat(finished, hero, byCombatant);
        };
        _combat.Portraits = portraits;
        _combat.HeroPortrait = Hero.Portrait;
        _combat.CardXp = definition => cardData.TryGetValue(definition, out CardResource? card) && _progress.Collection.Contains(card.Id)
            ? Isekai.Simulation.Progression.XpGauge.Fill(_progress.Card(card.Id).Xp, _progress.Rules.CardLevelThresholds)
            : null;
        _combat.CardGains = () => _lastCardGains;
        _combat.Feel = Rules.ToImpactTuning(Game.Instance.Settings.ScreenShake);
        _combat.Defense = Rules.ToDefenseTuning();
        _combat.ComboData = combos.ToDictionary(c => c.ToDefinition());
        _combat.ComboKnown = c => !c.Hidden || _progress.DiscoveredCombos.Contains(c.Id);
        _combat.DiscoverCombo = c => c.Hidden && _progress.DiscoverCombo(c.Id);
        _combat.AnimationSpeed = Rules.AnimationSpeed;
        _combat.FastSpeed = Rules.FastSpeed;
        _combat.OutcomeDetails = finished => string.Join("\n", new[] { ApplyRewards(finished, hero), ApplyCombatFatigue(finished, hero), LessonsText(lessons) }.Where(text => text.Length > 0));
        List<HexCoord> startChoices = CombatArenaGenerator.StartChoices(arena, heroStart, monsterStarts, radius);
        _combat.Begin(session, _arenaGrid!, Camera, Hud, views, cardData, startChoices);
        return true;
    }

    /// <summary>
    /// Le héros est sur la dalle d'un monstre : il l'attaque, avec l'initiative. Même un monstre
    /// qui fuirait le héros (bien plus faible) peut être attaqué : pas de victoire automatique, le
    /// combat se joue (§7.9). Épuisé, le héros ne peut pas attaquer (§7.8).
    /// </summary>
    private bool TryAttack()
    {
        if (IsGuest)
        {
            return false;
        }

        WorldMonster? prey = _monsters.FirstOrDefault(m => m.Cell == _heroCell && !m.Busy);
        if (prey is null || _combat is not null || InCampZone(_heroCell))
        {
            return false;
        }

        if (!_stamina.CanEngage)
        {
            Hud.Flash("ÉPUISÉ", "Trop épuisé pour attaquer.\nRepose-toi au feu de camp.");
            return false;
        }

        Log.Info(LogCategory, $"Le héros attaque : {prey.Data.Name}.");
        return TryEngage(heroHasInitiative: true, target: prey);
    }

    /// <summary>
    /// Remplace le monde par la carte du combat, posée à l'endroit du héros : le monde, le camp
    /// et les monstres qui ne combattent pas sont masqués ; les combattants rejoignent leurs cases.
    /// La couronne de décor autour de la zone de combat est voilée par le brouillard.
    /// </summary>
    private void ShowArena(HexMap display, int combatRadius, Dictionary<Combatant, UnitView> views)
    {
        _arenaGrid = new HexGridView { Name = "Arena", TileScale = 1f };
        AddChild(_arenaGrid);
        _arenaGrid.GlobalPosition = Grid.CellToWorld(_heroCell);
        _arenaGrid.Build(display);

        var fog = new FogOfWar(display);
        fog.AddAlwaysVisible(HexCoord.Range(HexCoord.Zero, combatRadius));
        fog.Reveal(display.Coords);
        fog.Update(HexCoord.Zero, 0);
        _arenaGrid.SetFog(fog);

        Grid.Visible = false;
        _campfire.Visible = false;
        foreach (WorldMonster monster in _monsters)
        {
            monster.View.Visible = false;
        }

        HideWorldLife();

        foreach ((Combatant combatant, UnitView view) in views)
        {
            view.Visible = true;
            view.SnapTo(_arenaGrid.CellToWorld(combatant.Position));
        }

        CameraRig.FollowTarget = null;
        CameraRig.SnapTo(_arenaGrid.GlobalPosition);
        CameraRig.PanWithMoveKeys = true;
        CameraRig.ZoomTo(CombatZoom);
    }

    /// <summary>Applique le résultat du combat au monde, puis y revient.</summary>
    private void EndCombat(CombatSession session, Combatant hero, Dictionary<Combatant, WorldMonster> byCombatant)
    {
        _combat = null;
        _engageAllowedAt = _time + EngageCooldown;

        foreach ((Combatant combatant, WorldMonster monster) in byCombatant)
        {
            monster.Hp = combatant.Hp;
            if (!combatant.IsAlive || combatant.HasFled)
            {
                // Un repaire vidé se repeuple au bout d'un long moment (les quêtes de chasse se
                // renouvellent aussi) ; un fuyard reviendra au prochain chargement.
                if (!combatant.IsAlive && !monster.Offspring)
                {
                    _defeatedSpawns.Add(monster.SpawnKey);
                    if (SlayVeteran(monster) is { Length: > 0 } fall)
                    {
                        Hud.Flash("VÉTÉRAN ABATTU", fall, 2.6);
                    }

                    _monsterRespawns.Add((monster.Data, monster.Home, _time + HeroKillRespawnDelay));
                }

                _monsters.Remove(monster);
                monster.View.QueueFree();
            }
            else
            {
                // Le survivant reste sur sa dalle du monde.
                monster.View.SnapTo(Grid.CellToWorld(monster.Cell));
                monster.NextThinkAt = _time + 2.0;
                // Le héros a fui : les survivants restent en alerte et le traquent un moment (§8.2).
                if (session.Outcome == CombatOutcome.Fled)
                {
                    monster.AlertUntil = _time + PursuitDuration;
                }
            }
        }

        // Les monstres qui ont tué le héros prennent du galon (vétérans).
        if (session.Outcome == CombatOutcome.Defeat)
        {
            foreach ((Combatant combatant, WorldMonster monster) in byCombatant.Where(p => p.Key.IsAlive && !p.Key.HasFled))
            {
                PromoteVeteran(monster, "héros", victimIsHero: true);
            }
        }

        if (session.Outcome == CombatOutcome.Defeat)
        {
            // Pénalité de mort à définir (§13) : pour l'instant, retour près du camp, PV pleins,
            // et l'expérience du combat est perdue (voir ApplyRewards).
            _heroHp = MaxHeroHp;
            // Le héros se réveille au village (ou au départ, sans village) : voir DeathPenalty.
            _heroCell = Village is not null ? _village : HexCoord.Zero;
            RefreshChunks();
            _heroInVillage = InVillage(_heroCell);
            _heroView.QueueFree();
            _heroView = UnitView.Create(Hero.Visual!, "Hero");
            AddChild(_heroView);
            ShowHeldItems();
            _heroView.GlobalPosition = Grid.CellToWorld(_heroCell);
        }
        else
        {
            _heroHp = System.Math.Min(MaxHeroHp, hero.Hp + _levelUpHeal);
            _heroView.Visible = true;
            _heroView.Scale = Vector3.One;
            _heroView.SnapTo(Grid.CellToWorld(_heroCell));
            _heroView.PlayIdle();
        }

        _arenaGrid?.QueueFree();
        _arenaGrid = null;
        Grid.Visible = true;
        _campfire.Visible = true;

        _levelUpHeal = 0;
        CameraRig.FollowTarget = _heroView;
        CameraRig.PanWithMoveKeys = false;
        CameraRig.ZoomTo(ExplorationZoom);
        RefreshFog();
        RefreshExplorationHud();
        SaveNow();
    }

    private void RefreshExplorationHud()
    {
        string xp = _progress.NextLevelXp is { } next ? $"XP {_progress.Xp} / {next}" : "XP MAX";
        string deck = string.Join(", ", _progress.Deck.Select(id => _cardsById.TryGetValue(id, out CardResource? card) ? card.Name : id));
        Hud.SetHeroPortrait(Hero.Portrait);
        string village = VillageHudText();
        Hud.UpdateHero(Hero.Name, _progress.Level, _heroHp, MaxHeroHp, 0, 0, $"{xp}   ·   DECK : {deck}" + (village.Length > 0 ? $"\n{village}" : string.Empty));
        Hud.UpdateStamina(_stamina.Current, _stamina.Max, StageText(_stamina.Stage), (int)_stamina.Stage);
    }

    private static string StageText(FatigueStage stage) => stage switch
    {
        FatigueStage.Rested => "EN FORME",
        FatigueStage.Tired => "FATIGUÉ",
        FatigueStage.Weary => "TRÈS FATIGUÉ",
        _ => "ÉPUISÉ",
    };

    /// <summary>Fatigue d'un combat (§7.8), appliquée quelle que soit l'issue, et sa ligne pour le message de fin.</summary>
    private string ApplyCombatFatigue(CombatSession session, Combatant hero)
    {
        FatigueStage before = _stamina.Stage;
        int staminaBefore = _stamina.Current;
        FatigueStage after = _stamina.Tire(_stamina.Rules.CombatFatigue(session, hero));
        int cost = staminaBefore - _stamina.Current;
        Log.Info(LogCategory, $"Fatigue du combat : −{cost}, endurance {_stamina.Current} / {_stamina.Max} ({after}).");

        string line = $"Endurance −{cost} ({_stamina.Current} / {_stamina.Max}).";
        if (after > before)
        {
            line += after switch
            {
                FatigueStage.Tired => $"\nTu es fatigué : −{_stamina.Rules.TiredDecisionPointPenalty} PD par tour et marche plus lente.",
                FatigueStage.Weary => "\nTu es très fatigué : des cartes Épuisement encombreront ta main.",
                _ => "\nTu es épuisé : tu ne peux plus engager de combat. Repose-toi au feu de camp.",
            };
        }

        return line;
    }

    /// <summary>Le deck du héros, chaque carte à son niveau.</summary>
    private List<CardDefinition> HeroDeck(Dictionary<CardDefinition, CardResource> cardData)
    {
        var deck = new List<CardDefinition>();
        foreach (string id in _progress.Deck)
        {
            if (_cardsById.TryGetValue(id, out CardResource? card))
            {
                // Carte d'une arme non portée : « morte », elle encombre la main (§7.1).
                CardDefinition definition = card.ToDefinition(_progress.Card(id).Level, _loadout.IsDead(card.Family));
                Register(card, cardData);
                cardData[definition] = card;
                deck.Add(definition);
            }
        }

        if (Fatigue.ExhaustionCard is { } exhaustion)
        {
            for (int i = 0; i < _stamina.ExhaustionCards; i++)
            {
                Register(exhaustion, cardData);
                deck.Add(exhaustion.ToDefinition());
            }
        }

        return deck;
    }

    /// <summary>
    /// Applique l'XP gagnée (cartes et personnage) et décrit les progrès pour le message de fin.
    /// Une défaite fait perdre l'expérience du combat.
    /// </summary>
    private string ApplyRewards(CombatSession session, Combatant hero)
    {
        _lastCardGains = new List<CombatHud.CardGain>();
        if (session.Outcome == CombatOutcome.Defeat)
        {
            int lost = DeathPenalty.Apply(_purse);
            Log.Info(LogCategory, $"Défaite : {lost} couronnes perdues.");
            string wake = Village is not null ? $"Tu te réveilles au {Village.Name}." : "Tu te réveilles au point de départ.";
            return $"{wake}\nL'expérience de ce combat est perdue" + (lost > 0 ? $", ainsi que {lost} couronnes." : ".");
        }

        CombatRewards rewards = CombatRewards.Compute(session, hero, _progress.Rules);
        Dictionary<string, int> xpBefore = rewards.Cards.Keys.ToDictionary(id => id, id => _progress.Card(id).Xp);
        ProgressReport report = _progress.Apply(rewards);
        // Jauges animées de l'avis de fin (§7.12) : elles remplacent les lignes « carte +N XP ».
        _lastCardGains = rewards.Cards
            .Where(kv => kv.Value.Xp > 0)
            .Select(kv => new CombatHud.CardGain(
                CardName(kv.Key),
                _cardsById.TryGetValue(kv.Key, out CardResource? art) ? art.Illustration : null,
                kv.Value.Xp,
                XpGauge.Segments(xpBefore[kv.Key], _progress.Card(kv.Key).Xp, _progress.Rules.CardLevelThresholds)))
            .ToList();
        Log.Info(LogCategory, $"XP : personnage +{rewards.CharacterXp}, cartes {string.Join(", ", rewards.Cards.Select(kv => $"{kv.Key} +{kv.Value.Xp}"))}.");

        var lines = new List<string>();
        // Carte de compétence rare (§7.1) : annoncée en premier, à la manière du « système ».
        foreach (string skillId in SkillDrops.Roll(session, hero, _skillDrops.Select(d => _dropChanceOverride is { } chance ? d with { Chance = chance } : d), _progress, _random))
        {
            Log.Info(LogCategory, $"Compétence rare obtenue : {skillId}.");
            lines.Add($"[ SYSTÈME ]  Vous avez acquis la compétence {CardName(skillId).ToUpperInvariant()} !\nÀ placer dans le deck au feu de camp.\n");
        }

        IReadOnlyDictionary<string, int> loot = Loot.Roll(session, hero, _lootDrops, _inventory, _random);
        if (loot.Count > 0)
        {
            Log.Info(LogCategory, $"Butin : {string.Join(", ", loot.Select(kv => $"{kv.Key} x{kv.Value}"))}.");
            lines.Add($"BUTIN : {string.Join(", ", loot.Select(kv => $"{ItemName(kv.Key)} ×{kv.Value}"))}");
        }

        lines.AddRange(AdvanceQuests(session, hero, loot));

        if (rewards.CharacterXp > 0)
        {
            lines.Add($"+{rewards.CharacterXp} XP");
        }

        if (report.LevelsGained > 0)
        {
            // Les PV gagnés avec le niveau s'ajoutent aussi aux PV actuels (appliqué dans EndCombat).
            _levelUpHeal += report.LevelsGained * _progress.Rules.HpPerLevel;
            lines.Add($"NIVEAU {_progress.Level} ATTEINT. PV max +{report.LevelsGained * _progress.Rules.HpPerLevel}.");
            int dpGained = _progress.Rules.BonusDecisionPoints(_progress.Level) - _progress.Rules.BonusDecisionPoints(_progress.Level - report.LevelsGained);
            if (dpGained > 0)
            {
                lines.Add($"+{dpGained} PD par tour !");
            }
        }

        if (report.DeckSlotsGained > 0)
        {
            lines.Add($"+{report.DeckSlotsGained} emplacement de deck : à remplir au feu de camp.");
        }

        foreach ((string cardId, int level) in report.CardLevelUps)
        {
            lines.Add($"{CardName(cardId)} passe au niveau {level}.");
            if (_cardsById.TryGetValue(cardId, out CardResource? card) && card.CanEvolve(level))
            {
                lines.Add($"{card.Name} peut évoluer : choisis sa voie au feu de camp.");
            }
        }

        lines.AddRange(UnlockHybrids());

        return string.Join("\n", lines);
    }

    /// <summary>Mémoire des monstres (§9), par espèce.</summary>
    private MonsterMemory _memory = new();

    /// <summary>Ligne de fin de combat : les espèces qui viennent d'apprendre à se méfier.</summary>
    private string LessonsText(List<string> species)
        => string.Join("\n", species.Distinct().Select(id => $"{MonsterDisplayName(id)} : l'espèce a appris à se méfier de tes coups préparés, et les esquivera désormais."));

    private string MonsterDisplayName(string id)
        => Spawns.Select(s => s.Monster).FirstOrDefault(m => m?.Id == id)?.Name ?? id;

    private string CardName(string id) => _cardsById.TryGetValue(id, out CardResource? card) ? card.Name : id;

    private string ItemName(string id) => _itemsById.TryGetValue(id, out ItemResource? item) ? item.Name : id;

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
