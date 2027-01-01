using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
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
using Isekai.Simulation.Controls;
using Isekai.Simulation.Feel;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Journal;
using Isekai.Simulation.Living;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Saves;
using Isekai.Simulation.Town;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>
/// Scène d'exploration : le héros marche librement, en temps réel, dans un paysage continu
/// (clavier ou souris ; voir WorldController.Walking.cs),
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
    public float WalkSpeed { get; set; } = 4.2f;

    /// <summary>Vitesse des monstres qui flânent, en m/s.</summary>
    [Export]
    public float MonsterWalkSpeed { get; set; } = 2.4f;

    /// <summary>Distance de la caméra en exploration : assez près pour suivre l'expédition.</summary>
    [ExportGroup("Caméra et combat")]
    [Export]
    public float ExplorationZoom { get; set; } = 17.5f;

    /// <summary>Distance de la caméra en combat, sur les petites cases.</summary>
    [Export]
    public float CombatZoom { get; set; } = 20f;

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
    private int _levelUpHeal;
    private Stamina _stamina = null!;
    private FogOfWar _fog = null!;
    private HexGridView? _arenaGrid;
    private float _yawBeforeCombat;
    private CampfireView _campfire = null!;

    /// <summary>Rayon (en m) autour du feu de camp que le héros ne traverse pas.</summary>
    private const float CampObstacleRadius = 3.5f;
    private readonly List<SkillDrop> _skillDrops = new();
    private readonly List<LootDrop> _lootDrops = new();
    private readonly Dictionary<string, ItemResource> _itemsById = new();
    private Inventory _inventory = new();
    private float? _dropChanceOverride;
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

        public HexCoord Cell { get; set; }

        public int Hp { get; set; }

        public bool IsMoving { get; set; }

        /// <summary>Ce qu'il sait de la présence du héros.</summary>
        public Awareness Awareness { get; } = new();

        /// <summary>Il charge ou détale (déplacement continu, voir <see cref="Stalk"/>).</summary>
        public bool Hunting { get; set; }

        public float RunSpeed { get; set; }

        /// <summary>D'où venait le bruit qu'il va voir, et jusqu'à quand il cherche.</summary>
        public Vector3? NoiseAt { get; set; }

        public double NoiseUntil { get; set; }

        /// <summary>Sous terre : le chemin qu'il suit vers ce bruit, ou pour revenir à son poste.</summary>
        public List<System.Numerics.Vector2> Errand { get; } = new();

        /// <summary>Où il s'est lancé à la poursuite du héros : il ne s'en éloigne pas à l'infini.</summary>
        public Vector3 ChasedFrom { get; set; }

        /// <summary>Il a renoncé et rentre ; rien d'autre ne l'intéresse jusque-là.</summary>
        public double HomingUntil { get; set; }

        /// <summary>Cône de vision au sol.</summary>
        public Decal? Cone { get; set; }

        /// <summary>« ? » ou « ! » au-dessus de lui.</summary>
        public Label3D? Mark { get; set; }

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

        /// <summary>Sa population (<c>null</c> : gardien, proie d'une chasse, mannequin ; il n'existe que pour un combat).</summary>
        public Herd? Herd { get; init; }

        /// <summary>Elle vit loin des chemins : seuls les brigands, qui n'ont pas de population, les fréquentent.</summary>
        public bool ShunsRoads => Herd is not null;

        /// <summary>L'alpha de son territoire : c'est lui qui porte les niveaux et le trophée.</summary>
        public bool IsAlpha { get; set; }

        public int Level => Data.Level + LevelBonus;

        /// <summary>Un gardien est plus coriace que ceux de son niveau.</summary>
        public float Toughness { get; set; } = 1f;

        public int MaxHp => (int)(Veterans.ScaledHp(Data.MaxHp, LevelBonus) * Toughness);

        /// <summary>Clé du territoire pour la mémoire des alphas.</summary>
        public string LairKey => Herd?.Land.LairKey ?? $"{Home.Q},{Home.R}";

        /// <summary>Nom affiché, titre de vétéran compris.</summary>
        public string DisplayName { get; set; } = "";

        /// <summary>L'alpha de la chasse en groupe.</summary>
        public bool IsQuarry { get; set; }

        /// <summary>La bête désignée pour une épreuve de rang.</summary>
        public bool IsExamBeast { get; set; }

        /// <summary>Il a vu les siens se battre et n'ose pas encore s'en mêler.</summary>
        public double WaryUntil { get; set; }

        /// <summary>C'est quelqu'un que le héros a déjà croisé (<see cref="Fugitives"/>).</summary>
        public string? FugitiveId { get; set; }

        /// <summary>Dégâts en plus, en pour cent (examinateurs de la guilde).</summary>
        public int Mastery { get; init; }

        /// <summary>L'alpha réveillé dans une ruine, le temps du combat.</summary>
        public bool IsGuardian { get; set; }

        /// <summary>Le maître d'un donjon : grand coup annoncé, colère à mi-vie.</summary>
        public bool IsMaster { get; set; }
    }

    public override void _Ready()
    {
        _saves = Game.Instance.Saves;
        SetUpLook();
        SetUpCoop();
        _ = OpenWorld();
    }

    /// <summary>
    /// Met le monde en place, une étape par image : l'écran de chargement reste vivant pendant ce temps. L'arbre
    /// est en pause, donc rien ne tourne dans un monde à moitié construit.
    /// </summary>
    private async Task OpenWorld()
    {
        GetTree().Paused = true;
        ProcessMode = ProcessModeEnum.Pausable;
        try
        {
            await BuildWorld();
        }
        catch (System.OperationCanceledException)
        {
            // Le joueur est reparti avant la fin.
            return;
        }
        catch (System.Exception error)
        {
            Log.Error(LogCategory, $"Le monde ne s'ouvre pas : {error}");
        }

        await SettleGraphics();
        if (!IsInstanceValid(this) || !IsInsideTree())
        {
            return;
        }

        GetTree().Paused = false;
        _worldOpen = true;
        Game.Instance.Loading.Finish();
    }

    /// <summary>Premier départ sur cet ordinateur : sous le rideau, on cherche l'image qu'il tient. « --detect » force la mesure.</summary>
    private async Task SettleGraphics()
    {
        bool forced = OS.GetCmdlineUserArgs().Contains("--detect");
        if (!GraphicsDetector.IsPossible || !IsInsideTree() || (!forced && (Game.Instance.Settings.GraphicsSettled || !Game.Instance.Loading.Visible || OS.GetCmdlineUserArgs().Any(a => a != ReviewArgument))))
        {
            return;
        }

        Game.Instance.Loading.Report(1f, "On règle l'image pour ton ordinateur…");
        await GraphicsDetector.Run(GetViewport());
    }

    /// <summary>Fin d'une étape du chargement : l'écran se redessine avant la suivante.</summary>
    private async Task Stage(float done, string next)
    {
        Log.Debug(LogCategory, $"Chargement {done:0.00}, t={Time.GetTicksMsec()} ms.");
        if (!Game.Instance.Loading.Visible)
        {
            return;
        }

        Game.Instance.Loading.Report(Mathf.Lerp(LoadingScreen.FilesShare, 1f, done), next);
        SceneTree tree = GetTree();
        await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        if (!IsInstanceValid(this) || !IsInsideTree())
        {
            throw new System.OperationCanceledException();
        }
    }

    private async Task BuildWorld()
    {
        await Stage(0.02f, "Les villages rallument leurs feux…");
        SetUpSettlements();
        _camp = new HexCoord(CampCell.X, CampCell.Y);
        // Seuls le départ et le camp sont forcés en prairie : un monstre peut vivre en pleine forêt.
        SetUpChunks();
        _fog = new FogOfWar(_map);
        _stamina = new Stamina(Fatigue.ToRules());
        _breath = new Breath(Fatigue.ToSprintRules());
        await Stage(0.10f, "Le héros retrouve ses affaires…");
        SetUpProgression();
        SetUpMagic();
        SetUpCareer();
        SetUpCamp();
        SetUpVillage();
        SetUpBag();
        SetUpTrades();
        SetUpInteractions();
        SetUpDice();

        _heroCell = HexCoord.Zero;
        _heroHp = MaxHeroHp;
        bool newGame = !LoadSave();
        await Stage(0.18f, "Les collines reprennent leur place…");
        var lands = new List<ChunkCoord>();
        RefreshChunks(force: true, later: lands);
        // Tous les paysages se calculent ensemble, sur les cœurs libres ; on les pose un par un.
        List<System.Threading.Tasks.Task<WorldTerrain.Draft>> drafts = lands.Select(c => System.Threading.Tasks.Task.Run(Grid.Terrain!.Plan(c.Cells(ChunkSize).Where(_map.Contains).ToList()))).ToList();
        for (int i = 0; i < lands.Count; i++)
        {
            PlantChunk(lands[i], await drafts[i]);
            await Stage(0.18f + (0.42f * (i + 1) / lands.Count), i < lands.Count / 2 ? "Les collines reprennent leur place…" : "Les arbres se souviennent d'où ils étaient…");
        }

        ApplyTraining();
        InEachVillage(RaiseGuild);
        InEachVillage(_ => SetUpVillagers());
        // Un seul village vit à la fois : celui du héros.
        InEachVillage(_ => HideVillagers());
        await Stage(0.70f, "Les villageois finissent leur nuit…");
        LookAround();
        RefreshVillagersVisibility();
        _heroView = NewHeroView();
        _heroView.GlobalPosition = StandingSpot(_heroCell);

        PlacePreys();
        foreach (MonsterSpawnResource spawn in Spawns)
        {
            if (spawn.Monster?.Visual is null)
            {
                Log.Error(LogCategory, "Apparition de monstre incomplète (monstre ou apparence manquant).");
                continue;
            }

            var cell = new HexCoord(spawn.Cell.X, spawn.Cell.Y);
            if (!IsLand(cell))
            {
                Log.Error(LogCategory, $"{spawn.Monster.Name} placé dans l'eau, en {cell}.");
                continue;
            }

            _activeLairs[cell] = spawn.Monster;
        }

        await Stage(0.76f, "Les monstres comptent les leurs…");
        SetUpWorldLife();
        await WakeWorld();
        await Stage(0.88f, "Les marchands chargent leurs carrioles…");
        SetUpTraining(newGame);
        _heroHp = newGame ? MaxHeroHp : _heroHp;

        await Stage(0.94f, "Le jour choisit son heure…");
        SetUpAtmosphere();
        // Une fois tout posé seulement : rien ne pousse au travers de quoi que ce soit.
        ClearOvergrowth();
        StartGathering();
        UnitView.Settle = SettleOnGround;
        CameraRig.FollowTarget = _heroView;
        CameraRig.GroundHeight = point => Indoors || InDen ? Town.TavernView.Depth : Grid.GroundHeight(point);
        CameraRig.IsBlocked = point => _den is { } den ? !den.HoldsCamera(point) : _room is not null ? _room.IsWall(point) : Hamlet is not null && (Hamlet.InsideBuilding(point) || Hamlet.Veils(point, _heroView.GlobalPosition + (Vector3.Up * 1.2f)));
        CameraRig.SnapTo(_heroView.GlobalPosition);
        CameraRig.ZoomTo(ExplorationZoom);
        RefreshFog(force: true);
        RefreshExplorationHud();
        Log.Info(LogCategory, $"Zone prête : {_map.Count} cases, {_monsters.Count} monstres.");
        // Deux images sous le rideau : la carte graphique y prépare ses matériaux, au lieu de saccader à l'arrivée.
        Node3D[] cast = Rehearse();
        await Stage(0.98f, "Presque…");
        await Stage(1f, "Bon retour.");
        await Game.Instance.Loading.LetRead();
        System.Array.ForEach(cast, c => c.QueueFree());
        Hud.ShowExploration();
        // Le monde est prêt : à partir d'ici, le service peut sauver la partie à tout moment.
        _saves.Capture = CaptureSave;
        _saves.AutoSaved += ShowAutoSaved;
        if (newGame)
        {
            SaveNow();
        }

        ApplyDevOptions();
        _worldReady = true;
    }

    /// <summary>
    /// Répétition générale, sous l'écran de chargement : ce qui servira en jeu (contours, terrain de combat, effets de
    /// coup) se prépare maintenant, au lieu d'arrêter l'image la première fois.
    /// </summary>
    private Node3D[] Rehearse()
    {
        ulong started = Time.GetTicksMsec();
        HexGridView.Prepare();
        int shells = Contour.Prepare(_gatherSpots.Values.Select(s => (Node3D)s.View).Append(_campfire).Concat(new Node3D?[] { _instructor, _weaponRack }.OfType<Node3D>()).Concat(_trainingDummies)
            .Concat(_settlements.SelectMany(v => v.Hamlet?.Walker.Outlinable ?? System.Array.Empty<Node3D>())).Concat(_settlements.SelectMany(v => v.Villagers).Select(v => (Node3D)v.View)).Concat(_monsters.Select(m => (Node3D)m.View)).Where(IsInstanceValid));
        foreach (MonsterResource kind in Species)
        {
            ConeTexture(Mathf.RoundToInt(kind.Senses.SightHalfAngle));
        }

        // La toute première sauvegarde coûte dix images, les suivantes rien : celle-ci n'est écrite nulle part.
        _ = SaveCodec.ToJson(CaptureSave());
        UnitView ghost = UnitView.Create(Hero.Visual!, "GhostRehearsal"), actor = UnitView.Create(Hero.Visual!, "Rehearsal");
        foreach (UnitView one in new[] { ghost, actor })
        {
            // Le jeu est en pause pendant le chargement ; eux jouent quand même.
            one.ProcessMode = ProcessModeEnum.Always;
            AddChild(one);
            one.SnapTo(_heroView.GlobalPosition);
        }

        AddChild(CombatGroundView.Rehearse(_heroView.GlobalPosition));
        ghost.MakeGhost(Colors.White);
        actor.Rehearse();
        Log.Info(LogCategory, $"Répétition : {shells} contours, {Time.GetTicksMsec() - started} ms.");
        return new Node3D[] { ghost, actor, RehearseArena() };
    }

    /// <summary>Un terrain de combat comme les vrais, le temps du chargement : ses arbres, ses pierres et ses dalles sont prêts au premier combat.</summary>
    private HexGridView RehearseArena()
    {
        const int Radius = 5;
        var neighbors = Enumerable.Range(0, 6).Select(_ => (HexCell?)null).ToList();
        HexMap display = CombatArenaGenerator.Generate(new HexCell(HexTerrain.Grass, HexFeature.Trees), neighbors, Radius, Radius + ArenaDressing, Seed, System.Array.Empty<HexCoord>(), ArenaPlace.Forest);
        var arena = new HexGridView { Name = "ArenaRehearsal", TileScale = 1f };
        AddChild(arena);
        arena.GlobalPosition = Grid.CellToWorld(_heroCell);
        arena.Build(display);
        var fog = new FogOfWar(display);
        fog.AddAlwaysVisible(display.Coords);
        fog.Reveal(display.Coords);
        fog.Update(HexCoord.Zero, 0);
        arena.SetFog(fog);
        arena.DarkenBeyond(Radius, ArenaDressing);
        ArenaScenery.Sow(arena, display, Radius, Colors.DarkGreen, Game.Instance.Settings.Foliage);
        ArenaScenery.Horizon(arena, (Radius + ArenaDressing) * arena.Layout.TileWidth, Colors.Gray, wooded: false, Seed);

        // Le calcul du premier combat aussi : un héros posé comme pour de vrai, qui ne jouera jamais.
        ArenaStarts starts = ArenaPlaces.Scatter(HexDirection.East, 1, Radius, 1, 0, null, false, new SeededRandom(Seed));
        _ = HeroFighter(starts.Hero, new Dictionary<CardDefinition, CardResource>(), new SeededRandom(Seed), fromShadow: false);
        Hud.ShowCombat();
        return arena;
    }

    private void ShowAutoSaved() => _toasts.Show(null, "Partie sauvegardée");

    public override void _Process(double delta)
    {
        _time += delta;
        AnnounceToPad();
        TickAtmosphere((float)delta);
        TickCompass();
        TickMusic();
        TickNature((float)delta);
        foreach (Settlement settlement in _settlements)
        {
            settlement.Label!.Visible = settlement.Known && !(InHamlet && settlement == _here);
        }

        // Sans déplacement au clavier, les touches de marche servent à regarder autour.
        CameraRig.FreeLook = _combat is null;
        CameraRig.Shoulder = InDen;
        CameraRig.PanWithMoveKeys = _combat is not null || (!InHamlet && !WalksWithKeys);
        TickSprint((float)delta);
        TickMeal();
        if (_ending is { } told && !MenuOpen && _combat is null)
        {
            _ = PlayEnding(told);
        }

        FollowToGuild();
        WatchHamletBorder();
        // Avant tout le reste : l'autre joueur ne doit pas se figer parce que celui-ci lit un menu.
        ThinkCoop();
        if (InHamlet)
        {
            // Pendant la visite du hameau, le monde est figé ; l'heure et les habitants continuent.
            ThinkVillagers();
            TickExpeditions();
            ThinkDirector();
            if (Indoors)
            {
                TickRoom();
            }

            return;
        }

        if (_combat is not null)
        {
            EndJump();
        }

        if (_combat is not null || MenuOpen)
        {
            _heroVelocity = Vector3.Zero;
            RefreshOffer();
            return;
        }

        if (InDen)
        {
            // Sous terre, le monde d'en haut attend.
            if (!_changingRoom)
            {
                TickDen((float)delta);
            }

            RefreshOffer();
            return;
        }

        LeadTraining();
        if (_combat is not null || MenuOpen)
        {
            return;
        }

        TickPlanting();
        TickRoad((float)delta);
        if (_combat is not null)
        {
            return;
        }

        if (_gathering || InCart || _waking)
        {
            TickFishing((float)delta);
            _heroVelocity = Vector3.Zero;
        }
        else
        {
            WalkHero((float)delta);
            CarryHero();
        }

        if (_combat is not null)
        {
            return;
        }

        WalkEscort((float)delta);
        KeepHuntAlive();
        KeepExamAlive();
        RefreshOffer();
        Grid.Terrain!.SetFocus(_heroView.GlobalPosition);

        // En invité, le monde est simulé par l'hôte : on n'affiche que ses instantanés.
        if (!IsGuest)
        {
            Stalk((float)delta);
            if (_combat is not null)
            {
                return;
            }

            foreach (WorldMonster monster in _monsters.ToList())
            {
                if (!monster.IsMoving && !monster.Busy && !monster.Hunting && _time >= monster.NextThinkAt)
                {
                    Think(monster);
                }
            }

            ThinkWorldLife();
            ThinkDirector();
            ThinkPendingFights();
        }

        ThinkVillagers();
    }

    /// <summary>Marcher au clavier peut se couper dans les options ; le stick d'une manette, jamais.</summary>
    private static bool WalksWithKeys => Game.Instance.Settings.KeyboardMovement || InputActions.OnPad;

    /// <summary>Dit à la manette ce que fait le joueur. Dans une fenêtre, elle n'a besoin de rien.</summary>
    private void AnnounceToPad()
    {
        if (MenuOpen)
        {
            return;
        }

        if (_combat is not null)
        {
            if (_combat.PadContext is { } fight)
            {
                Game.Instance.Pad.Announce(fight);
            }
        }
        else if (_worldReady)
        {
            Game.Instance.Pad.Announce(PadContext.Walk);
        }
    }

    public override void _UnhandledInput(InputEvent inputEvent)
    {
        if (_combat is not null || MenuOpen || _gathering || _waking)
        {
            return;
        }

        if (!InHamlet && inputEvent is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
        {
            if (InDen)
            {
                ClickDen();
            }
            else if (!InCart && !Perched)
            {
                ClickWorld();
            }

            GetViewport().SetInputAsHandled();
        }
        else if (!InHamlet && _offer is { } offer && inputEvent.IsActionPressed(InputActions.Interact))
        {
            // Une action qui se maintient se joue dans TickHold.
            if (offer.Hold <= 0f)
            {
                _hold.Spend();
                Accept(offer);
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
        else if (inputEvent.IsActionPressed(InputActions.Trades))
        {
            OpenTrades();
            GetViewport().SetInputAsHandled();
        }
        else if (inputEvent.IsActionPressed(InputActions.Journal))
        {
            OpenJournal();
            GetViewport().SetInputAsHandled();
        }
        else if (inputEvent.IsActionPressed(InputActions.WorldMap))
        {
            OpenWorldMap();
            GetViewport().SetInputAsHandled();
        }
        else if (inputEvent.IsActionPressed(InputActions.Career))
        {
            OpenGuildCard();
            GetViewport().SetInputAsHandled();
        }
        else if (inputEvent.IsActionPressed(InputActions.SwapWeapon))
        {
            SwapWeapons();
            GetViewport().SetInputAsHandled();
        }
        else if (inputEvent.IsActionPressed(InputActions.Jump) && !inputEvent.IsEcho())
        {
            Jump();
            GetViewport().SetInputAsHandled();
        }
        else if (inputEvent.IsActionPressed(InputActions.Crouch) && CanCrouch)
        {
            Crouch(!_crouching);
            GetViewport().SetInputAsHandled();
        }
        else if (inputEvent.IsActionPressed(InputActions.Mount))
        {
            ToggleMount();
            GetViewport().SetInputAsHandled();
        }
        else if (inputEvent.IsActionPressed(InputActions.Bestiary))
        {
            OpenBestiary();
            GetViewport().SetInputAsHandled();
        }
        else if (inputEvent.IsActionPressed(InputActions.Skills))
        {
            OpenSkills();
            GetViewport().SetInputAsHandled();
        }
        else if (inputEvent.IsActionPressed(InputActions.Meditate))
        {
            OpenMeditation();
            GetViewport().SetInputAsHandled();
        }
        else if (inputEvent.IsActionPressed(InputActions.Cancel))
        {
            _pauseMenu.Open();
            GetViewport().SetInputAsHandled();
        }
    }

    // ───────────────────────────── Feu de camp ─────────────────────────────

    private int MaxHeroHp => Hero.MaxHp + _progress.BonusHp + HeroStats.MaxHp + Skilled(SkillEffect.MaxHp);

    // ───────────────────────────── Sauvegarde ─────────────────────────────

    /// <summary>Reprend la partie choisie au menu (sinon : nouvelle partie, rien à faire).</summary>
    /// <returns>Vrai si le héros reprend sa route ; faux s'il commence, même dans un monde qui existe déjà.</returns>
    private bool LoadSave()
    {
        if (_saves.TakePendingLoad() is not { } save)
        {
            return false;
        }

        // Le monde a vécu pendant l'absence du joueur (§12) ; ce qui est au héros l'a attendu.
        _daysAway = WorldCatchUp.Days(save.SavedAtUtc, System.DateTime.UtcNow.AddHours(HoursAwayOption()));
        save = WorldCatchUp.Skip(save, _daysAway);

        // Un personnage tout neuf peut commencer chez un ami : le monde existe déjà, lui n'a encore rien.
        bool fresh = save.Hero.IsNew;
        _progress = fresh ? _progress : SaveCodec.Restore(Progression.ToRules(), save.Hero);
        _progress.RepairSkills(_skillTree);
        LoadEquipment(save.Hero);
        LoadMagic(save);
        LoadCareer(save);
        _tutorial = new Tutorial(save.Hero.Tutorial ?? TutorialStep.Done);
        _lessons = new LessonBook(save.Hero.Lessons);
        LoadFirstDays(save.Hero);
        _inventory = new Inventory(save.Hero.Items);
        // Les « plantes inconnues » n'existent plus (29/12/2026) : elles se tressaient deux par deux en vacoa.
        void Braid(Inventory bag)
        {
            if (bag.Count("unknown_plant") is > 0 and var plants && bag.TryRemove("unknown_plant", plants))
            {
                bag.Add("plant_fiber", plants * 2);
            }
        }

        Braid(_inventory);
        _bagLayout = new BagLayout(save.Hero.Piles);
        _trophies = new TrophyRoom(save.Hero.Trophies);
        _fishLog = save.Hero.Fishing ?? new FishingSave();
        _chest = new Stash(save.Hero.Chest, save.Hero.ChestPiles, save.Hero.ChestWeapons);
        Braid(_chest.Items);
        LoadTrades(save);
        _stamina = fresh ? _stamina : new Stamina(Fatigue.ToRules(), save.Hero.Stamina);
        _training = new Training(save.Hero.Training);
        _memory = new MonsterMemory(save.World.MonsterLessons);
        _veterans = new Veterans(save.World.Veterans);
        _deadParties.UnionWith(save.World.DeadParties);
        foreach ((string party, int mood) in save.World.PartyMoods)
        {
            _partyMoods[party] = mood;
        }

        foreach ((string id, VisitorSave visitor) in save.World.Visitors)
        {
            _visitors[id] = visitor;
        }

        _recruited.AddRange(save.World.RecruitedParties);
        _heroHp = System.Math.Clamp(save.Hero.Hp, 1, MaxHeroHp);
        // Le monde peut changer entre deux versions : une dalle devenue impraticable renvoie au départ.
        _heroCell = IsLand(save.Hero.Cell) && save.Hero.Cell != _camp ? save.Hero.Cell : HexCoord.Zero;
        _livingSave = save.World.Living;
        _spoils.AddRange(save.World.Spoils);
        _carcasses.AddRange(save.World.Carcasses);
        _heaps.AddRange(save.World.Heaps);
        _hauled.AddRange(save.World.Hauled);
        ReturnShipments(save.World.Cores);
        _encounters = save.World.Encounters;
        _trailLog = save.World.Trails;
        _stories = new StoryLog(save.World.Stories);
        _erasures = new Erasures(save.World.Erased);
        LoadWatcher(save);
        foreach (DungeonState dungeon in save.World.Dungeons)
        {
            _dungeonStates[dungeon.Id] = dungeon;
        }

        _lapsed.AddRange(save.World.Lapsed);
        _ownsHorse = save.Hero.Horse;
        _practiceRecord = save.Hero.PracticeRecord;
        _fog.Remember(CellRuns.Decode(save.World.Explored));
        _exploredRuins.UnionWith(save.World.ExploredRuins.Select(ParseCell).OfType<HexCoord>());
        _blessings.Restore(save.Hero.Blessings);
        foreach ((string dungeon, OutingRecord record) in save.Hero.Outings)
        {
            _outingRecords[dungeon] = record;
        }

        foreach ((string key, int day) in save.World.ShrineDays)
        {
            if (ParseCell(key) is { } cell)
            {
                _shrineDays[cell] = day;
            }
        }

        _climbed.UnionWith(save.World.Climbed.Select(ParseCell).OfType<HexCoord>());
        foreach (LootHeap chest in save.World.SummitHeaps)
        {
            if (ParseCell(chest.Ruin) is { } cell)
            {
                _summitHeaps[cell] = chest;
            }
        }

        foreach (RuinRecord record in save.World.RuinRecords)
        {
            _ruinRecords[new HexCoord(record.Q, record.R)] = record;
        }

        // Une ancienne partie ne disait pas quand : les jours se comptent à partir d'aujourd'hui.
        foreach (HexCoord ruin in _exploredRuins.Where(r => !_ruinRecords.ContainsKey(r)).ToList())
        {
            _ruinRecords[ruin] = new RuinRecord(ruin.Q, ruin.R, 1, save.World.PlaySeconds);
        }

        _wokenRuins.UnionWith(save.World.WokenRuins.Select(ParseCell).OfType<HexCoord>());
        _fugitives = new Fugitives(save.World.Fugitives, save.World.FugitiveCount);
        foreach ((string great, GreatBeastState trail) in save.World.Greats)
        {
            _greats[great] = trail;
        }

        _rumors = new RumorBook(save.World.Rumors, save.World.News);
        _chronicle = new Chronicle(save.World.Chronicle);
        LoadVillageSave(save);
        _meal = save.Hero.Meal;
        // Campement établi ailleurs avec un kit (§7.1).
        if (save.World.CampQ is { } campQ && save.World.CampR is { } campR && IsLand(new HexCoord(campQ, campR)))
        {
            _camp = new HexCoord(campQ, campR);
            _campfire.GlobalPosition = Grid.SetDown(Grid.CellToWorld(_camp), 1.6f, 0f);
        }
        Log.Info(LogCategory, $"Partie reprise : niveau {_progress.Level}, {_progress.Collection.Count} cartes.");
        return !fresh;
    }

    /// <summary>
    /// Sauvegarde automatique (après un combat, au camp, en marchant, en quittant). Pendant un
    /// combat, c'est l'état d'avant le combat qui est écrit : quitter en plein combat revient à fuir.
    /// </summary>
    private void SaveNow()
    {
        _nextAutoSaveAt = _time + WalkAutoSaveInterval;
        _saves.SaveSoon();
        LeaveTrace();
        WriteJournalReport();
    }

    /// <summary>Photographie de la partie, que le service de sauvegarde demande quand il en a besoin.</summary>
    private SaveGame CaptureSave() => new()
    {
        Hero = SaveCodec.Capture(_progress, _heroHp, _stamina.Current, _awaitingReturn ? (Village is not null ? VillageCell : HexCoord.Zero) : _heroCell, _inventory, _purse.Copper, _ownLoadout ?? _loadout) with
        {
            Training = _training.Learned.Order().ToList(),
            Worn = _outfit.Worn.ToDictionary(kv => kv.Key, kv => kv.Value),
            Belt = _outfit.Belt.ToList(),
            Professions = _crafts.Capture(),
            Habits = _habits.Capture(),
            Recipes = _crafts.Learned.Order().ToList(),
            Helped = _crafts.CaptureHelp(),
            Piles = _bagLayout.Capture(_inventory),
            Chest = _chest.Items.Items.ToDictionary(i => i.Key, i => i.Value),
            ChestPiles = _chest.Layout.Capture(_chest.Items),
            ChestWeapons = _chest.Weapons.ToList(),
            Trophies = _trophies.Capture(),
            Fishing = _fishLog,
            Finds = _collection,
            Tutorial = _tutorial.Step,
            Lessons = _lessons.Capture(),
            FirstDay = _firstDays.Current?.Id,
            FirstDeeds = _firstDays.Deeds.OrderBy(d => d).ToList(),
            Hands = _marks.Capture(),
            Magic = _magic.Capture(),
            Career = _career.Capture(),
            QuestsDone = _questsDone,
            GroupHunts = _groupHunts,
            Look = _look,
            Meal = _meal,
            Blessings = _blessings.Capture(),
            Outings = _outingRecords.ToDictionary(o => o.Key, o => o.Value),
            Horse = _ownsHorse,
            PracticeRecord = _practiceRecord,
            Perfect = _upkeep.Perfect.ToList(),
            Fine = _upkeep.Fine.ToList(),
            Handled = _upkeep.Handled.ToDictionary(kv => kv.Key, kv => kv.Value),
            Wear = _upkeep.Wear.ToDictionary(kv => kv.Key, kv => kv.Value),
        },
        World = new WorldSave
        {
            Living = _living?.Capture() ?? _livingSave,
            Spoils = _spoils.ToList(),
            Carcasses = _carcasses.ToList(),
            Heaps = _heaps.ToList(),
            RuinRecords = _ruinRecords.Values.OrderBy(r => r.Q).ThenBy(r => r.R).ToList(),
            Hauled = _hauled.ToList(),
            Encounters = _encounters,
            Trails = _trailLog,
            Stories = _stories.Capture(),
            Erased = _erasures.Capture(),
            WatchedUntil = _watcher.EndsAt,
            Dungeons = _living?.Depths.Capture() ?? _dungeonStates.Values.OrderBy(d => d.Id, System.StringComparer.Ordinal).ToList(),
            Lapsed = _lapsed.ToList(),
            Fugitives = _fugitives.All.ToList(),
            FugitiveCount = _fugitives.Count,
            Greats = _greats.ToDictionary(kv => kv.Key, kv => kv.Value),
            ExploredRuins = _exploredRuins.Select(c => $"{c.Q},{c.R}").Order().ToList(),
            Climbed = _climbed.Select(CellKey).Order().ToList(),
            SummitHeaps = _summitHeaps.Values.ToList(),
            ShrineDays = _shrineDays.ToDictionary(s => $"{s.Key.Q},{s.Key.R}", s => s.Value),
            Explored = CellRuns.Encode(_fog.Explored),
            PlaySeconds = PlaySeconds,
            Bestiary = _bestiary.Capture(),
            Hunt = _hunt,
            LastHunt = _lastHunt,
            MonsterLessons = _memory.Lessons.ToDictionary(kv => kv.Key, kv => kv.Value),
            Veterans = _veterans.Records.ToDictionary(kv => kv.Key, kv => kv.Value),
            Villages = CaptureVillages(),
            WokenRuins = _wokenRuins.Select(c => $"{c.Q},{c.R}").Order().ToList(),
            Rumors = _rumors.Known.ToList(),
            News = _rumors.News.ToList(),
            Chronicle = _chronicle.Capture(),
            DeadParties = _deadParties.Order().ToList(),
            PartyMoods = _partyMoods.Where(m => m.Value != 0).ToDictionary(m => m.Key, m => m.Value),
            RecruitedParties = _recruited.ToList(),
            Visitors = _visitors.ToDictionary(v => v.Key, v => v.Value),
            CampQ = _camp.Q,
            CampR = _camp.R,
            Gathered = _gathered.ToDictionary(kv => $"{kv.Key.Q},{kv.Key.R}", kv => kv.Value),
        },
        Guild = _guild.Capture() with { Fates = _fates.Capture(), Tracking = _tracking.Capture(), Clauses = _clauses.Capture() },
    };

    /// <summary>En marchant : une sauvegarde au plus toutes les <see cref="WalkAutoSaveInterval"/> secondes.</summary>
    private void SaveIfDue()
    {
        if (_time >= _nextAutoSaveAt)
        {
            SaveNow();
        }
    }

    public override void _ExitTree()
    {
        UnitView.Settle = null;
        Note(NoteKind.Session, "Fin de séance");
        SaveNow();
        _saves.Capture = null;
        _saves.AutoSaved -= ShowAutoSaved;
    }

    /// <summary>Progression du héros : cartes de l'arme (et leurs évolutions), deck de départ.</summary>
    private void SetUpProgression()
    {
        SetUpEquipment();
        // « --level=N » : un héros déjà avancé (arbre de compétences, équilibre).
        int level = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--level=", System.StringComparison.Ordinal)) is { } asked && int.TryParse(asked["--level=".Length..], out int wanted) ? wanted : Hero.Level;
        _progress = new HeroProgress(Progression.ToRules(), level, Hero.Weapons.SelectMany(FirstCards), Hero.Deck.Select(c => c.Id));

        // Le coup de chaque maître de donjon.
        foreach (CardResource card in Catalog.Dungeons.SelectMany(d => d.DeepCards.Append(d.MasterCard)).OfType<CardResource>().SelectMany(c => c.WithEvolutions()))
        {
            _cardsById[card.Id] = card;
        }

        // Cartes de compétence rares que lâchent les monstres de la zone (§7.1).
        foreach (MonsterResource monster in Species)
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

        SetUpQuarters();
    }

    private void SetUpCamp()
    {
        // Le camp occupe une grande dalle : on l'agrandit pour qu'il se voie de loin.
        _campfire = CampfireView.Create();
        _campfire.Scale *= 2f;
        AddChild(_campfire);
        _campfire.GlobalPosition = Grid.SetDown(Grid.CellToWorld(_camp), 1.6f, 0f);

        // Menu de pause (Échap en exploration).
        _pauseMenu = new PauseMenu { Name = "PauseMenu" };
        AddChild(_pauseMenu);
        _pauseMenu.SkillsRequested += OpenSkills;
        _pauseMenu.MainMenuRequested += () => Game.Instance.Flow.ChangeState(GameStateId.MainMenu);

        _campMenu = new CampMenu { Name = "CampMenu" };
        AddChild(_campMenu);
        _campMenu.TradesRequested += OpenTrades;
        _campMenu.SupperTurned += () => _supper = Next(Suppers(), _supper, orNone: true);
        _campMenu.CareTurned += CareNow;
        _campMenu.Closed += () =>
        {
            Log.Info(LogCategory, $"Départ du camp, deck : {string.Join(", ", _progress.Deck)}.");
            NoticeDeeds();
            RefreshExplorationHud();
            SaveNow();
        };
    }

    /// <summary>Marche jusqu'à côté du feu, puis ouvre le camp.</summary>
    private void GoToCamp()
    {
        Vector3 fire = Grid.CellToWorld(_camp);
        Vector3 away = _heroView.GlobalPosition - fire;
        away.Y = 0f;
        if (away.Length() <= CampObstacleRadius + 1.2f)
        {
            OpenCamp();
            return;
        }

        WalkTo(fire + away.Normalized() * (CampObstacleRadius + 0.5f), OpenCamp);
    }

    /// <summary>Écran Deck (touche C) : les cartes, leur niveau et leur XP, en consultation (§7.12).</summary>
    private void OpenDeck()
    {
        StopWalking();
        _campMenu.Open(_progress, _cardsById, () => (_heroHp, MaxHeroHp), _stamina, () => { }, CanAddToDeck, readOnly: true, traitOf: id => TraitOf(id)?.ToTrait(), combos: ComboLines);
    }

    private void OpenCamp()
    {
        PruneDeck();
        StopWalking();
        _heroView.FaceTowards(Grid.CellToWorld(_camp));
        _campMenu.Open(_progress, _cardsById, () => (_heroHp, MaxHeroHp), _stamina, () => SleepOutside(), CanAddToDeck, traitOf: id => TraitOf(id)?.ToTrait(), combos: ComboLines, night: ReadBivouac);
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

        // « --help-chance=100 » : les groupes voisins proposent toujours leur aide (tests).
        if (args.FirstOrDefault(a => a.StartsWith("--help-chance=", System.StringComparison.Ordinal)) is { } helpArg
            && int.TryParse(helpArg["--help-chance=".Length..], out int helpChance))
        {
            _helpChanceOverride = helpChance;
        }

        // « --press=Down,Down,Enter » : frappe ces touches une à une (positions physiques) pour tester les menus au clavier.
        if (args.FirstOrDefault(a => a.StartsWith("--press=", System.StringComparison.Ordinal)) is { } pressArg)
        {
            PressKeys(pressArg["--press=".Length..].Split(','));
        }

        // « --hold=move_back » : maintient une touche d'action (tester le déplacement au clavier).
        foreach (string held in args.Where(a => a.StartsWith("--hold=", System.StringComparison.Ordinal)))
        {
            Input.ActionPress(held["--hold=".Length..]);
        }

        // « --give-loot » : un exemplaire de chaque objet de butin de la zone (tester le sac).
        if (args.Contains("--rares"))
        {
            // Les pièces rares, pour les voir et les essayer.
            Catalog.Items.Where(i => i.IsRare).ToList().ForEach(i => _inventory.Add(i.Id, 1));
        }

        if (args.Contains("--give-loot"))
        {
            foreach (string itemId in _itemsById.Keys)
            {
                _inventory.Add(itemId, 1);
            }
        }

        // « --skills=id1,id2 » : compétences déjà apprises (l'arbre s'ouvre avec « --press=T »).
        if (args.FirstOrDefault(a => a.StartsWith("--skills=", System.StringComparison.Ordinal)) is { } known)
        {
            known["--skills=".Length..].Split(',').ToList().ForEach(_progress.LearnSkill);
            _progress.RepairSkills(_skillTree);
            ApplyAmbidexterity();
        }

        // « --worn=part » : tout l'équipement a déjà servi (jauges d'usure, réparations).
        if (args.FirstOrDefault(a => a.StartsWith("--worn=", System.StringComparison.Ordinal)) is { } used && float.TryParse(used["--worn=".Length..], System.Globalization.CultureInfo.InvariantCulture, out float share))
        {
            foreach (string id in _loadout.Owned.Concat(_outfit.Worn.Values).ToList())
            {
                _upkeep.Use(id, SolidityOf(id), (int)(SolidityOf(id) * share));
            }
        }

        // « --equip=arme1,arme2 » : donne et porte ces armes (tests de l'équipement).
        if (args.FirstOrDefault(a => a.StartsWith("--equip=", System.StringComparison.Ordinal)) is { } equip)
        {
            WearForTest(equip["--equip=".Length..].Split(','));
            // « --left=worn_sword » : celle-ci passe dans la main gauche (avec « --skills=…,ambidextre »).
            if (args.FirstOrDefault(a => a.StartsWith("--left=", System.StringComparison.Ordinal)) is { } left)
            {
                Log.Info(LogCategory, EquipLeft(left["--left=".Length..]));
            }
        }

        // « --rack » ouvre le râtelier de la formation ; « --rack=battle_axe » essaie cette arme.
        if (args.FirstOrDefault(a => a == "--rack" || a.StartsWith("--rack=", System.StringComparison.Ordinal)) is { } rackArg)
        {
            _heroView.SnapTo(Grid.OnGround(Grid.CellToWorld(HexCoord.Zero) + RackOffset + new Vector3(0f, 0f, 1.6f)));
            if (Catalog.TrialWeapons.FirstOrDefault(w => rackArg == $"--rack={w.Id}") is { } trial)
            {
                Callable.From(() => TryWeapon(trial)).CallDeferred();
            }
            else
            {
                Callable.From(OpenRack).CallDeferred();
            }
        }

        // « --bag » : ouvre le sac (captures d'écran).
        // « --bag » ouvre le sac ; « --bag=iron_helm,iron_boots » enfile d'abord ces pièces (avec « --level= ») et montre la première.
        if (args.FirstOrDefault(a => a == "--bag" || a.StartsWith("--bag=", System.StringComparison.Ordinal)) is { } bagArg)
        {
            Callable.From(() =>
            {
                string[] pieces = bagArg.Contains('=') ? bagArg.Split('=')[1].Split(',') : System.Array.Empty<string>();
                foreach (string piece in pieces)
                {
                    _inventory.Add(piece, 1);
                    _outfit.Equip(piece, _inventory);
                }

                ((IBagHost)this).OutfitChanged();
                OpenBag();
                if (pieces.Length > 0)
                {
                    _bagMenu.PointAt($"worn:{_outfit.Worn.FirstOrDefault(w => w.Value == pieces[0]).Key}");
                }
            }).CallDeferred();
        }

        // « --map[=N] » : déplie la carte du monde, après avoir « vu » N cases autour du départ.
        if (args.FirstOrDefault(a => a.StartsWith("--map", System.StringComparison.Ordinal)) is { } map)
        {
            _fog.Remember(HexCoord.Range(new HexCoord(3, 4), map.Contains('=') ? map.Split('=')[1].ToInt() : 0));
            Callable.From(OpenWorldMap).CallDeferred();
        }

        // « --counter » (avec --hall) : deux papiers à faire valider, face à la réceptionniste.
        if (args.Contains("--counter"))
        {
            GetTree().CreateTimer(1.2).Timeout += DemoCounter;
        }

        // « --journal[=empty|met] » : ouvre le carnet, avec trois quêtes prises au tableau, vide, ou à la page des rencontres (captures d'écran).
        if (args.Any(a => a.StartsWith("--journal", System.StringComparison.Ordinal)))
        {
            Callable.From(() =>
            {
                if (args.Contains("--journal=met"))
                {
                    DemoCompanies();
                    OpenJournal(JournalPage.Companies);
                    return;
                }

                DemoJournal(args.Contains("--journal=empty"));
            }).CallDeferred();
        }

        // « --story=five_cups:who,where[:open|:journal] » : rejoue ces choix et se place devant la scène qui suit (captures d'écran).
        if (args.FirstOrDefault(a => a.StartsWith("--story=", System.StringComparison.Ordinal)) is { } storyArg)
        {
            GetTree().CreateTimer(1.0).Timeout += () => DemoStory(storyArg["--story=".Length..].Split(':'));
        }

        // « --fall » : ouvre le choix du retour après une défaite (captures d'écran).
        if (args.Contains("--fall"))
        {
            Callable.From(() => ChooseReturn(_heroCell)).CallDeferred();
        }

        // « --first-day=swap[:done|:talk] » : un pas des premiers jours, à faire, déjà fait ou en train d'être raconté (captures d'écran).
        if (args.FirstOrDefault(a => a.StartsWith("--first-day=", System.StringComparison.Ordinal)) is { } dayArg)
        {
            string[] wanted = dayArg["--first-day=".Length..].Split(':');
            _firstDays = new FirstDays(Days(), wanted[0], wanted.Length > 1 ? Days().Where(d => d.Id == wanted[0]).Select(d => d.Deed) : null);
            RefreshObjective();
            if (wanted.Contains("talk") && FirstStep is { } telling)
            {
                Callable.From(() =>
                {
                    if (telling.Person == HildaId)
                    {
                        TalkToInstructor();
                    }
                    else if (Villagers.FirstOrDefault(v => v.Data.Id == telling.Person) is { } listener)
                    {
                        TalkTo(listener);
                    }
                }).CallDeferred();
            }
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

        // « --settlement=1 » : place le héros au second village ; les options suivantes parlent de celui-là.
        if (args.FirstOrDefault(a => a.StartsWith("--settlement=", System.StringComparison.Ordinal)) is { } settlementArg
            && int.TryParse(settlementArg["--settlement=".Length..], out int nth) && _settlements.ElementAtOrDefault(nth) is { } settled)
        {
            StandOn(settled.Cell);
            Discover(settled);
            RefreshFog(force: true);
        }

        // « --balance=world » : quatre cents jours de monde sans personne, avec les vraies données.
        if (args.Contains("--balance=world"))
        {
            BalanceWorld(400);
            return;
        }

        if (args.Any(a => a.StartsWith("--balance", System.StringComparison.Ordinal)))
        {
            Callable.From(MeasureBalance).CallDeferred();
        }

        FilmCamera.Install(this, _heroView);

        // « --aerial=C:/dossier » : photographie le monde entier vu du ciel, puis se ferme.
        if (args.FirstOrDefault(a => a.StartsWith("--aerial=", System.StringComparison.Ordinal)) is { } aerial)
        {
            _ = PhotographWorld(aerial["--aerial=".Length..]);
        }

        // « --show=ruin » (roll, awake, table, thirteen, brawl, fists, meals, song) : va à cette scène et l'ouvre.
        if (args.FirstOrDefault(a => a.StartsWith("--show=", System.StringComparison.Ordinal)) is { } showArg)
        {
            Callable.From(() => ShowScene(showArg["--show=".Length..])).CallDeferred();
        }

        // « --village=1 » ouvre directement la fenêtre du marchand (2 : l'auberge…) ; « --who=corvin » : chez cette personne.
        if (args.FirstOrDefault(a => a == "--village" || a.StartsWith("--village=", System.StringComparison.Ordinal)) is { } villageArg && Village is not null)
        {
            int tab = int.TryParse(villageArg.Split('=').ElementAtOrDefault(1), out int index) ? index : 0;
            string? who = args.FirstOrDefault(a => a.StartsWith("--who=", System.StringComparison.Ordinal))?["--who=".Length..];
            Callable.From(() => _villageMenu.Open(this, tab, Village?.Villagers.FirstOrDefault(v => who is null ? v.ServiceLabel.Length > 0 && v.ServiceTab == tab : v.Id == who))).CallDeferred();
        }

        // « --hamlet » : entre directement dans le hameau visitable ; « --hamlet=x,z » y place le
        // héros à ce point du hameau (captures d'écran).
        if (args.FirstOrDefault(a => a.StartsWith("--water", System.StringComparison.Ordinal)) is { } waterArg)
        {
            // Au bord de l'eau la plus proche, en la regardant ; « --water=60 » tourne la vue d'autant (captures).
            Callable.From(() =>
            {
                bool Wet(HexCoord c) => _world.CellAt(c).Terrain == HexTerrain.Water;
                (HexCoord lake, HexCoord bank) = HexCoord.Range(HexCoord.Zero, 24).Where(Wet)
                    .SelectMany(w => HexCoord.Ring(w, 1).Where(n => !Wet(n) && _world.CellAt(n).Feature == HexFeature.None && !InAnyHamlet(Grid.CellToWorld(n))).Select(n => (w, n)))
                    .OrderByDescending(p => HexCoord.Range(p.w, 2).Count(Wet) - (0.4 * p.n.DistanceTo(HexCoord.Zero))).First();
                StandOn(bank);
                Vector3 shore = Grid.CellToWorld(bank), deep = Grid.CellToWorld(lake);
                _heroView.SnapTo(Grid.OnGround(shore.Lerp(deep, 0.2f)));
                CameraRig.RestoreYaw(Mathf.Atan2(shore.X - deep.X, shore.Z - deep.Z) + Mathf.DegToRad((waterArg.Split('=').ElementAtOrDefault(1) ?? "0").ToFloat()));
                CameraRig.SnapTo(_heroView.GlobalPosition);
                RefreshFog(force: true);
            }).CallDeferred();
        }

        if (args.FirstOrDefault(a => a == "--hamlet" || a.StartsWith("--hamlet=", System.StringComparison.Ordinal)) is { } hamletArg && Village is not null)
        {
            string[] at = hamletArg.Split('=').ElementAtOrDefault(1)?.Split(',') ?? new[] { "0", "19" };
            _heroCell = VillageCell;
            if (Hamlet is not null && at.Length >= 2 && float.TryParse(at[0], System.Globalization.CultureInfo.InvariantCulture, out float x) && float.TryParse(at[1], System.Globalization.CultureInfo.InvariantCulture, out float z))
            {
                // « --hamlet=x,z,lacet » : la caméra regarde alors dans cette direction (degrés, repère du hameau).
                _here!.Welcomed = true;
                _heroView.SnapTo(Hamlet.ToGlobal(new Vector3(x, 0f, z)));
                // Devant les murs d'une ville, on est déjà sur une autre dalle : c'est elle qui lève la brume.
                _heroCell = Village.IsRemote ? Grid.WorldToCell(_heroView.GlobalPosition) : VillageCell;
                RefreshChunks();
                float look = at.Length > 2 ? float.Parse(at[2], System.Globalization.CultureInfo.InvariantCulture) : 0f;
                CameraRig.RestoreYaw(Hamlet.Rotation.Y + Mathf.DegToRad(look));
                _heroView.FaceTowards(Hamlet.ToGlobal(new Vector3(x, 0f, z - 5f)));
                CameraRig.SnapTo(_heroView.GlobalPosition);
                RefreshFog();
            }
        }

        // « --tavern » : entre dans la taverne du village ; « --tavern=x,z,lacet » y place le héros.
        if (args.FirstOrDefault(a => a == "--tavern" || a.StartsWith("--tavern=", System.StringComparison.Ordinal)) is { } tavernArg)
        {
            Callable.From(() =>
            {
                ArriveIn(Tavern);
                StandIn(Tavern, tavernArg);
            }).CallDeferred();
        }

        // « --house=home_1 » : entre dans cette maison ; « --house=home_1=x,z,lacet[,distance] » y place le héros ;
        // « --settlement=1 » choisit le village.
        if (args.FirstOrDefault(a => a.StartsWith("--house=", System.StringComparison.Ordinal)) is { } houseArg)
        {
            Callable.From(() =>
            {
                string[] where = houseArg["--house=".Length..].Split('=', 2);
                Town.HouseView? house = BackRoom(where[0]) ?? Houses.FirstOrDefault(h => h.Place == where[0]);
                ArriveIn(house);
                if (house == Knackery && Species.FirstOrDefault(s => s.Id == "honey_bear") is { } beast)
                {
                    _hauled.Add(new Carcass(beast.Id, 0, 0, 6, PlaySeconds));
                    LayOnSlab();
                }

                // On vient pour une image : personne ne nous met dehors, même la nuit.
                _wornOutWelcomeAt = double.MaxValue;
                Villagers.ForEach(PutInPlace);
                RefreshVillagersVisibility();
                StandIn(house, where.Length > 1 ? "=" + where[1] : string.Empty);
            }).CallDeferred();
        }

        // « --hall » : entre dans le hall de la guilde ; « --hall=x,z,lacet » y place le héros ;
        // « --board » : va droit au tableau de quêtes ; « --board=read », « take » ou « other » y fait un
        // geste au ralenti : lire, arracher, voir quelqu'un se servir (captures d'écran).
        if (args.FirstOrDefault(a => a == "--hall" || a.StartsWith("--board", System.StringComparison.Ordinal) || a.StartsWith("--hall=", System.StringComparison.Ordinal)) is { } hallArg)
        {
            Callable.From(() =>
            {
                ArriveInHall();
                if (hallArg.StartsWith("--board", System.StringComparison.Ordinal))
                {
                    // « --rank-points=12 » : l'encart du rang, à moitié rempli (20 : l'épreuve est ouverte).
                    if (args.FirstOrDefault(a => a.StartsWith("--rank-points=", System.StringComparison.Ordinal)) is { } points)
                    {
                        _guild.AddRankPoints(int.Parse(points.Split('=')[1], System.Globalization.CultureInfo.InvariantCulture), Guild.QuestsPerRank);
                    }

                    OpenBoard();
                    ShowBoardGesture(hallArg.Split('=').ElementAtOrDefault(1));
                }
                else
                {
                    StandIn(Hall, hallArg);
                }
            }).CallDeferred();
        }

        // « --brawl » (avec --hall ou --tavern) : une bagarre éclate tout de suite ; « --brawl=12 » fige l'image 12 s après son début.
        if (args.FirstOrDefault(a => a == "--brawl" || a.StartsWith("--brawl=", System.StringComparison.Ordinal)) is { } brawl)
        {
            foreach (Town.TavernView room in Taverns)
            {
                room.Crowd.ForcedBrawl = brawl.Contains('=') ? double.Parse(brawl.Split('=')[1], System.Globalization.CultureInfo.InvariantCulture) : 1e6;
            }
        }

        // « --move=Eat,1.2 » (avec --hall ou --tavern) : toute la salle fait ce geste, figé 1,2 s après son début.
        if (args.FirstOrDefault(a => a.StartsWith("--move=", System.StringComparison.Ordinal)) is { } move)
        {
            string[] shown = move.Split('=')[1].Split(',');
            foreach (Town.TavernView room in Taverns)
            {
                room.Crowd.Shown = (System.Enum.Parse<TalkMove>(shown[0]), shown.Length > 1 ? double.Parse(shown[1], System.Globalization.CultureInfo.InvariantCulture) : 1e6);
            }
        }

        // « --talk=Toast,3.9 » (avec --hall ou --tavern) : toutes les tables jouent cette scène (voir TalkKind), figée au bout de 3,9 s ;
        // « --bard » : le barde vient de finir son air, la salle applaudit (captures d'écran).
        if (args.FirstOrDefault(a => a.StartsWith("--talk=", System.StringComparison.Ordinal)) is { } talk)
        {
            string[] scene = talk["--talk=".Length..].Split(',');
            foreach (Town.TavernView room in Taverns)
            {
                room.Crowd.Forced = (System.Enum.Parse<TalkKind>(scene[0]), scene.Length > 1 ? double.Parse(scene[1], System.Globalization.CultureInfo.InvariantCulture) : 1e6);
            }
        }

        if (args.Contains("--bard"))
        {
            GetTree().CreateTimer(4.0).Timeout += () => (_room as Town.TavernView)?.Bard.EndPiece();
        }

        // « --gesture=recette » ou « --gesture=dress » : joue ce geste au ralenti (captures d'écran).
        if (args.FirstOrDefault(a => a.StartsWith("--gesture=", System.StringComparison.Ordinal)) is { } gesture)
        {
            ShowGesture(gesture["--gesture=".Length..]);
        }

        // « --at-village » : place le héros devant le porche du village (captures d'écran).
        if (args.Contains("--at-village") && Village is not null)
        {
            _heroView.SnapTo(Hamlet!.GatePosition);
            _heroCell = Grid.WorldToCell(_heroView.GlobalPosition);
            CameraRig.RestoreYaw(Hamlet.Rotation.Y);
            CameraRig.SnapTo(_heroView.GlobalPosition);
            RefreshFog();
        }

        // « --signpost=0 » : devant le premier écriteau de la route de la capitale (captures d'écran).
        if (args.FirstOrDefault(a => a.StartsWith("--signpost=", System.StringComparison.Ordinal)) is { } board
            && _signposts.ElementAtOrDefault(int.Parse(board["--signpost=".Length..], System.Globalization.CultureInfo.InvariantCulture)) is { } post)
        {
            Vector3 before = Grid.OnGround(post.ToGlobal(new Vector3(-0.12f, 0f, -0.42f)));
            _heroCell = Grid.WorldToCell(before);
            RefreshChunks();
            _heroView.SnapTo(before);
            _heroView.FaceTowards(post.GlobalPosition);
            CameraRig.RestoreYaw(post.Rotation.Y + Mathf.Pi);
            CameraRig.SnapTo(before);
            RefreshFog(force: true);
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

        // « --near=monstre » : place le héros à 3 dalles du repaire de ce monstre (tests) ; on l'amène s'il n'y en a pas ici.
        string? near = args.FirstOrDefault(a => a.StartsWith("--near=", System.StringComparison.Ordinal));
        if (near is not null
            && _monsters.All(m => m.Data.Id != near["--near=".Length..]) && Species.FirstOrDefault(m => m.Id == near["--near=".Length..]) is { } brought)
        {
            SpawnMonster(brought, HexCoord.Range(_camp, 10).Where(c => c.DistanceTo(_camp) >= 7 && _map.IsWalkable(c) && _map.Contains(c)).OrderBy(c => c.Q).ThenBy(c => c.R).First());
        }

        if (near is not null
            && _monsters.FirstOrDefault(m => m.Data.Id == near["--near=".Length..]) is { } target
            && HexCoord.Ring(target.Home, 3).Where(_map.IsWalkable).OrderBy(c => c.DistanceTo(HexCoord.Zero)).Cast<HexCoord?>().FirstOrDefault() is { } spot)
        {
            _heroCell = spot;
            _heroView.GlobalPosition = Grid.CellToWorld(spot);
            CameraRig.SnapTo(_heroView.GlobalPosition);
            RefreshFog();
        }

        // « --stalk=monstre,mètres,back|front » : pose ce monstre au nord du héros, de dos ou de face
        // (essais de la détection).
        if (args.FirstOrDefault(a => a.StartsWith("--stalk=", System.StringComparison.Ordinal)) is { } stalk
            && stalk["--stalk=".Length..].Split(',') is { Length: 3 } how
            && _monsters.FirstOrDefault(m => m.Data.Id == how[0]) is { } watched)
        {
            Vector3 hero = _heroView.GlobalPosition;
            Vector3 at = SettleOnGround(hero + (Vector3.Forward * float.Parse(how[1], System.Globalization.CultureInfo.InvariantCulture)));
            watched.View.SnapTo(at);
            watched.View.FaceNow(how[2] == "back" ? at + Vector3.Forward : hero);
            watched.Cell = Grid.WorldToCell(at);
            watched.NextThinkAt = _time + 60.0;
            _heroView.FaceNow(at);
            CameraRig.RestoreYaw(0f);
            RefreshFog(force: true);
        }

        // « --crouch » : le héros est accroupi (essais de la discrétion, captures).
        if (args.FirstOrDefault(a => a.StartsWith("--work=", System.StringComparison.Ordinal)) is { } workArg)
        {
            FilmWork(workArg["--work=".Length..].Split(','));
        }

        if (args.Contains("--swing"))
        {
            SwingForever();
        }

        if (args.Contains("--crouch"))
        {
            Crouch(true);
        }

        // « --studio=dossier[,nom@moment@tour…] » : le studio photo, puis le jeu se ferme.
        if (args.FirstOrDefault(a => a.StartsWith("--studio=", System.StringComparison.Ordinal)) is { } studio)
        {
            string[] wanted = studio["--studio=".Length..].Split(',');
            var room = new PhotoStudio { Name = "PhotoStudio" };
            AddChild(room);
            room.Run(Catalog, wanted[0], wanted[1..]).ContinueWith(_ => Callable.From(() => Game.Instance.Quit(0)).CallDeferred());
        }

        // « --parade=monstre,monstre… » : ces espèces, immobiles, alignées devant la caméra (contrôle des modèles) ;
        // « --perform » : elles marchent, courent, jouent tous leurs gestes, encaissent et tombent (contrôle des animations).
        if (args.FirstOrDefault(a => a.StartsWith("--parade=", System.StringComparison.Ordinal)) is { } parade)
        {
            string[] names = parade["--parade=".Length..].Split(',');
            for (int i = 0; i < names.Length; i++)
            {
                string aside = $"res://Data/Monsters/Anciens/{names[i]}.tres"; // les espèces mises de côté se contrôlent aussi
                if ((Species.FirstOrDefault(m => m.Id == names[i]) ?? (ResourceLoader.Exists(aside) ? GD.Load<MonsterResource>(aside) : null)) is not { } species)
                {
                    continue;
                }

                Vector3 hero = _heroView.GlobalPosition;
                Vector3 at = SettleOnGround(hero + new Vector3((i - ((names.Length - 1) * 0.5f)) * 2.6f, 0f, 3.5f));
                SpawnMonster(species, Grid.WorldToCell(at));
                WorldMonster shown = _monsters[^1];
                shown.View.SnapTo(at);
                shown.View.FaceNow(at + new Vector3(0.6f, 0f, 2f));
                _monsters.Remove(shown); // une statue : elle ne pense pas et ne se bat pas
                if (args.Contains("--perform"))
                {
                    Perform(shown.View, species);
                }
            }

            CameraRig.RestoreYaw(0f);
            RefreshFog(force: true);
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
            bool attacked = args.Contains("--attacked");
            // « --with=goblin_raider,goblin_archer » : avec ceux-là, pour voir un vrai groupe.
            List<WorldMonster>? pack = args.FirstOrDefault(a => a.StartsWith("--with=", System.StringComparison.Ordinal)) is { } with
                ? with["--with=".Length..].Split(',').Select(id => Extra(Species.First(m => m.Id == id), foe.Cell)).Prepend(foe).ToList()
                : null;
            // « --helped » : on rejoint le combat du premier groupe d'aventuriers, qui a son meneur.
            _helped = args.Contains("--helped") ? _parties.FirstOrDefault(p => p.Members.Count > 0) : null;
            Callable.From(() => Clash(foe, first: !attacked, pack)).CallDeferred();
        }

        // « --gaze=-15,40 » : inclinaison et orientation du regard en degrés, pour photographier le ciel.
        if (args.FirstOrDefault(a => a.StartsWith("--gaze=", System.StringComparison.Ordinal)) is { } gaze)
        {
            string[] angles = gaze["--gaze=".Length..].Split(',');
            CameraRig.Gaze(angles[0].ToFloat());
            if (angles.Length > 1)
            {
                CameraRig.RestoreYaw(Mathf.DegToRad(angles[1].ToFloat()));
            }
        }

        // « --roadmap=0,0,90,Captures/plan.png » : les chemins vus de haut, sans fenêtre (centre x et z, côté en mètres).
        if (args.FirstOrDefault(a => a.StartsWith("--roadmap=", System.StringComparison.Ordinal)) is { } drawn)
        {
            DrawRoadmap(drawn["--roadmap=".Length..].Split(','));
            GetTree().Quit();
            return;
        }

        // « --census » : ce qui vit et ce qui pousse, par anneau autour du départ.
        if (args.Contains("--census"))
        {
            TakeCensus();
            GetTree().Quit();
            return;
        }

        // « --distance=40 » : recul de la caméra (captures).
        if (args.FirstOrDefault(a => a.StartsWith("--distance=", System.StringComparison.Ordinal)) is { } recoil)
        {
            CameraRig.ZoomTo(recoil["--distance=".Length..].ToFloat());
        }

        // « --overlaps=1/3 » : cherche ce qui se traverse, lieu par lieu (WorldController.Probes.Overlaps.cs).
        if (args.FirstOrDefault(a => a.StartsWith("--overlaps=", System.StringComparison.Ordinal)) is { } overlaps)
        {
            Callable.From(() => { _ = ListOverlaps(overlaps["--overlaps=".Length..]); }).CallDeferred();
        }

        // « --probe » : le jeu se contrôle lui-même puis se ferme (WorldController.Probes.cs).
        if (args.Any(a => a.StartsWith("--probe", System.StringComparison.Ordinal)))
        {
            if (!IsGuest && args.Contains("--probe=duo"))
            {
                MarkDuoWorld();
            }

            Callable.From(RunProbes).CallDeferred();
        }

        ApplyMagicOptions(args);
        ApplyCareerOptions(args);
        StartJournal();

        // « --pause » : ouvre le menu de pause (captures d'écran).
        if (args.Contains("--pause"))
        {
            Callable.From(() => _pauseMenu.Open()).CallDeferred();
        }
        else if (args.Contains("--pause=keys"))
        {
            Callable.From(() => _pauseMenu.OpenOptions(OptionsPage.Keys)).CallDeferred();
        }
        else if (args.Contains("--pause=ask"))
        {
            // Un ami d'essai nous invite pendant qu'on joue (avec « --demo-friends »).
            (Game.Instance.Net.Social as Isekai.Platform.DemoSocialService)?.PretendInvited("demo1");
        }
        else if (args.Contains("--pause=friends"))
        {
            Callable.From(_pauseMenu.OpenFriends).CallDeferred();
        }
        else if (args.Contains("--pause=options"))
        {
            Callable.From(() => _pauseMenu.OpenOptions()).CallDeferred();
        }
        else if (args.Contains("--pause=display"))
        {
            Callable.From(() => _pauseMenu.OpenOptions(OptionsPage.Display)).CallDeferred();
        }
        else if (args.Contains("--pause=comfort"))
        {
            Callable.From(() => _pauseMenu.OpenOptions(OptionsPage.Comfort)).CallDeferred();
        }
    }

    /// <summary>Le héros est dans un lieu sûr, camp, centre de formation ou village (§7.1 : hors de portée des monstres).</summary>
    private bool InCampZone(HexCoord cell) => cell.DistanceTo(_camp) <= CampSafeRadius || cell == HexCoord.Zero || InVillage(cell);

    // ───────────────────────────── Monstres ─────────────────────────────

    /// <summary>
    /// La vie d'un monstre quand rien ne l'inquiète, dalle par dalle. Dès qu'il perçoit le héros, c'est
    /// <see cref="Stalk"/> qui le mène, en temps réel.
    /// </summary>
    private void Think(WorldMonster monster)
    {
        monster.NextThinkAt = _time + 1.2 + _random.Next(0, 20) / 10.0;
        // Vie du monde (WorldController.Life.cs) : querelle de territoire, incursion, retour au repaire.
        if (monster.Data.Temperament != Temperament.Timid && ThinkTerritory(monster))
        {
            return;
        }

        if (_random.Next(0, 100) < 45 && ExplorationAi.PickWanderStep(_map, monster.Cell, monster.Home, monster.Data.WanderRadius, _random, OccupiedCells(monster), monster.ShunsRoads ? c => NearRoad(c) : null) is { } step)
        {
            MoveMonster(monster, step);
        }
    }

    private async void MoveMonster(WorldMonster monster, HexCoord cell)
    {
        monster.IsMoving = true;
        // Visible pendant le pas si le héros voit la case de départ ou d'arrivée.
        monster.View.Visible = _combat is null && (_fog.IsVisible(monster.Cell) || _fog.IsVisible(cell));
        monster.Cell = cell; // la case est réservée dès le départ
        await monster.View.MoveAlong(new[] { Grid.CellToWorld(cell) }, MonsterWalkSpeed);
        monster.IsMoving = false;
        if (_combat is null)
        {
            monster.View.Visible = _fog.IsVisible(monster.Cell);
        }
    }

    /// <summary>
    /// Recalcule ce que voit le héros et met à jour le brouillard et les monstres : un monstre
    /// n'est affiché que sur une case visible (une case explorée montre le terrain, pas qui s'y trouve).
    /// </summary>
    private void RefreshFog(bool force = false, bool walking = false)
    {
        bool moved = RefreshChunks(walking: walking);
        if (LookFromHere() || force || moved)
        {
            Grid.SetFog(_fog, immediate: force);
        }

        foreach (WorldMonster monster in _monsters)
        {
            monster.View.Visible = _fog.IsVisible(monster.Cell);
        }

        RefreshWorldLifeVisibility();
        // Sur une terre inconnue, le sol ne se voit pas : un autel ou un écriteau y paraîtrait suspendu dans le vide.
        foreach (Node3D small in _shrines.Where(s => !s.Data.IsTemple).Select(s => s.View).Concat(_signposts))
        {
            HexCoord cell = Grid.WorldToCell(small.GlobalPosition);
            small.Visible = _fog.IsVisible(cell) || _fog.Explored.Contains(cell);
        }

        WatchTheCity();

        RefreshGathering();
        RefreshCarcasses();
        RefreshHeaps();
    }

    private HashSet<HexCoord> OccupiedCells(WorldMonster except)
    {
        HashSet<HexCoord> cells = _monsters.Where(m => m != except).Select(m => m.Cell).ToHashSet();
        cells.UnionWith(PartyCells());
        cells.Add(_heroCell);
        // Les monstres n'entrent ni au centre de formation, ni dans la zone du camp, ni dans le village.
        cells.Add(HexCoord.Zero);
        cells.UnionWith(HexCoord.Range(_camp, CampSafeRadius));
        cells.UnionWith(VillageCells());
        return cells;
    }

    // ───────────────────────────── Combat ─────────────────────────────

    /// <summary>
    /// Engage le combat au contact d'un monstre (§8.1). Le combat se joue sur une carte à
    /// part, en petites cases, tirée de la grande dalle où se trouve le héros : une dalle de
    /// forêt donne un combat entre les arbres. Les monstres voisins du déclencheur (une meute)
    /// s'y joignent.
    /// </summary>
    /// <param name="heroHasInitiative">Le héros a repéré l'autre en premier (il joue d'abord).</param>
    /// <param name="trigger">Le monstre au contact.</param>
    /// <param name="foes">Adversaires déjà connus (combat d'un groupe que le héros rejoint) ; sinon le déclencheur et sa meute.</param>
    /// <param name="preparation">Durée de la préparation, si elle est déjà entamée.</param>
    /// <param name="fromShadow">Le héros frappe accroupi, sans avoir été vu : ses coups portent plus au premier tour.</param>
    /// <param name="melee">Une seconde bande, déjà aux prises avec la première.</param>
    /// <param name="training">Combat contre un mannequin : seul à seul, permis en lieu sûr, sans enjeu.</param>
    private bool TryEngage(bool heroHasInitiative, WorldMonster trigger, bool training = false, List<WorldMonster>? foes = null, double? preparation = null, bool fromShadow = false, Melee? melee = null)
    {
        if (IsGuest && _loneFoes is null)
        {
            // En partie à deux, c'est l'hôte qui dit quand un combat commence.
            return false;
        }

        // Une bête qui se bat déjà au loin a son combat à finir : engagée deux fois, elle disparaîtrait au milieu du nôtre.
        bool taken = foes is null && !training && trigger.Busy;
        if (_combat is not null || MenuOpen || taken || (!training && !_campBreached && InCampZone(_heroCell)))
        {
            return false;
        }

        bool Hostile(WorldMonster m) => !m.Busy && TemperOf(m) == Temperament.Aggressive;
        StopWalking();
        _sparring = training;
        if (!training && heroHasInitiative && !_stamina.CanEngage)
        {
            // Épuisement total (§7.8) : le héros ne peut plus engager le combat lui-même. Le
            // monstre l'attaque, et c'est donc lui qui a l'initiative.
            heroHasInitiative = false;
        }

        // Le déclencheur, et les monstres hostiles collés à lui ou au héros (une meute chasse ensemble).
        // La bête qui te bat (§9.4 bis) se bat seule : elle ne s'invite pas dans une rixe de gobelins, et personne ne l'aide.
        List<WorldMonster> fighters = foes ?? (training || IsRival(trigger) ? new List<WorldMonster> { trigger } : _monsters
            .Where(m => m == trigger || (Hostile(m) && !IsRival(m) && (m.Cell.DistanceTo(trigger.Cell) <= 1 || m.Cell.DistanceTo(_heroCell) <= 1)))
            .OrderBy(m => m == trigger ? 0 : 1)
            .ThenBy(m => m.Cell.DistanceTo(trigger.Cell))
            .ToList());
        if (foes is null && !training)
        {
            // Plusieurs bandes au même endroit : face à un débutant, les dernières hésitent et restent à l'écart.
            int stay = Muster.Size(fighters.Select(m => m.Level).ToList(), _progress.Level, JoiningParties().Sum(p => p.Members.Count));
            fighters.Skip(stay).ToList().ForEach(m => m.WaryUntil = _time + WaryTime);
            fighters.RemoveRange(stay, fighters.Count - stay);
        }

        // Contre un mannequin, tout est réglé d'avance ; le terrain d'essai de Hilda, lui, joue de vrais combats.
        bool dummyFight = training && foes is null;

        // L'endroit décide du terrain (ArenaPlaces) ; la rencontre, de l'écart et du côté d'où vient l'ennemi.
        int arenaSeed = Seed ^ (_heroCell.Q * 7919) ^ (_heroCell.R * 104729) ^ (int)(_time * 1000);
        var layout = new SeededRandom(arenaSeed ^ 0x5EED);
        List<WorldParty> joining = training ? new List<WorldParty>() : JoiningParties();
        int companions = joining.Sum(p => p.Members.Count);
        var neighbors = Enumerable.Range(0, 6)
            .Select(i => _map.TryGet(_heroCell.Neighbor((HexDirection)i), out HexCell cell) ? cell : (HexCell?)null)
            .ToList();
        ArenaPlace place = training ? ArenaPlace.Plain : FightPlace(neighbors);
        int radius = dummyFight ? Rules.ArenaRadius : ArenaPlaces.Radius(place, fighters.Count + companions + 1 + (melee?.Others.Count ?? 0), layout);
        HexDirection direction = CombatArenaGenerator.DirectionBetween(_heroCell, trigger.Cell);
        // Attaqué, on n'a pas le temps de prendre ses distances : une bête rapide est à un tour de là. Et qui frappe dans le dos y est.
        bool closed = InDen || _map[_heroCell].Feature is HexFeature.Trees or HexFeature.Rock || _atmosphere.Darkness > 0.6f;
        int? opening = training ? null : fromShadow ? 1 : heroHasInitiative ? null : CombatArenaGenerator.Opening(trigger.Data.ChaseSpeed, closed);
        List<WorldParty> helpers = training ? new List<WorldParty>() : Helpers(fighters, joining);
        FightPlan plan = training ? _trialPlan ?? new FightPlan() : melee is not null ? new FightPlan() : PlanFight(fighters, trigger, arenaSeed);
        int wards = plan.Ward is null ? 0 : 1;
        (int rivals, int helped) = melee is null ? (0, 0) : melee.Helped ? (0, melee.Others.Count) : (melee.Others.Count, 0);
        // Contre un mannequin, on se tient toujours au même endroit.
        (HexCoord dummyHero, HexCoord dummy) = CombatArenaGenerator.StartCells(direction, _heroCell.DistanceTo(trigger.Cell), radius, opening);
        ArenaStarts starts = dummyFight
            ? new ArenaStarts(dummyHero, new[] { dummy }, System.Array.Empty<HexCoord>())
            : ArenaPlaces.Scatter(direction, _heroCell.DistanceTo(trigger.Cell), radius, fighters.Count + rivals, companions + wards + helped + helpers.Sum(p => p.Members.Count), opening, !heroHasInitiative && trigger.Data.ToAiProfile().PackTactics, layout);
        (HexCoord heroStart, HexCoord monsterStart, IReadOnlyList<HexCoord> monsterStarts) = (starts.Hero, starts.Monsters[0], starts.Monsters);
        if (rivals > 0)
        {
            // Deux bandes, chacune de son côté : partagées par une ligne qui part du héros.
            (Vector3 us, Vector3 them) = (Grid.CellToWorld(heroStart), monsterStarts.Select(c => Grid.CellToWorld(c)).Aggregate(Vector3.Zero, (a, b) => a + b) / monsterStarts.Count);
            monsterStarts = monsterStarts.OrderBy(c => (them - us).Cross(Grid.CellToWorld(c) - them).Y).ToList();
        }

        HexMap display = CombatArenaGenerator.Generate(_map[_heroCell], neighbors, radius, radius + ArenaDressing, arenaSeed, starts.All.ToList(), place);
        HexMap arena = display.Extract(HexCoord.Zero, radius);

        var cardData = new Dictionary<CardDefinition, CardResource>();
        var views = new Dictionary<Combatant, UnitView>();
        var combatRandom = new SeededRandom(arenaSeed);

        // Le mélange des pioches a son propre hasard : celui du combat repart ainsi du même point chez l'autre joueur.
        var shuffle = new SeededRandom(arenaSeed ^ 0x3C5A);
        Combatant hero = HeroFighter(heroStart, cardData, shuffle, fromShadow && heroHasInitiative);
        views[hero] = _heroView;

        var monsters = new List<Combatant>();
        var byCombatant = new Dictionary<Combatant, WorldMonster>();
        var portraits = new Dictionary<Combatant, Texture2D>();
        // Une meute a un chef : s'il tombe, le moral des autres s'effondre (§9).
        int? leader = PackLeader.Pick(fighters.Select(m => (m.Data.Id, m.Level, m.MaxHp, m.Data.ToAiProfile().PackTactics)).ToList());
        int id = 1;
        var helpedBeasts = new Dictionary<Combatant, WorldMonster>();
        Combatant Enlist(WorldMonster monster, int number, HexCoord start, bool isLeader, Team team = Team.Monsters)
        {
            var combatant = new Combatant(number, isLeader ? $"{monster.DisplayName} (chef)" : monster.DisplayName, monster.Data.Id, team, monster.Level, monster.MaxHp, monster.Data.DecisionPoints, start, ToDeck(monster.Data.Deck, cardData), shuffle, _memory.Apply(monster.Data.Id, FightingSpirit(monster)), monster.Hp) { Pace = monster.Data.Pace, IsLeader = isLeader, Power = dummyFight ? 0 : Difficulty.MonsterPower() + Rules.Bite, IsHeavy = monster.Data.IsHeavy, IsFireproof = monster.Data.IsFireproof, WalksWebs = monster.Data.WalksWebs, Armor = monster.Data.Armor, CritChance = monster.Data.CritChance, Mastery = monster.Mastery + (dummyFight ? 0 : Rules.Ferocity) };
            monster.IsMoving = false;
            views[combatant] = monster.View;
            if (monster.Data.Portrait is { } portrait)
            {
                portraits[combatant] = portrait;
            }

            (team == Team.Players ? helpedBeasts : byCombatant)[combatant] = monster;
            return combatant;
        }

        foreach ((WorldMonster monster, HexCoord start) in fighters.Zip(monsterStarts))
        {
            monsters.Add(Enlist(monster, id, start, leader == id - 1));
            id++;
        }

        foreach ((WorldMonster monster, HexCoord start) in rivals == 0 ? Enumerable.Empty<(WorldMonster, HexCoord)>() : melee!.Others.Zip(monsterStarts.Skip(fighters.Count)))
        {
            monsters.Add(Enlist(monster, id++, start, isLeader: false, Team.Rivals));
        }

        int late = WaveId;
        List<IReadOnlyList<Combatant>> waves = plan.Waves.Select(w => (IReadOnlyList<Combatant>)w.Select(m => Enlist(m, late++, HexCoord.Zero, isLeader: false)).ToList()).ToList();

        // Groupes d'aventuriers proches ou engagés : ils jouent juste après le héros (§10).
        var allies = AddAllies(joining, starts.Allies, cardData, views, portraits, hero.FromShadow);
        _lastAllies = allies.Count;
        Combatant? ward = null;
        if (plan.Ward is { Visual: { } wardLook } inDanger && allies.Count < starts.Allies.Count)
        {
            ward = WardFighter(inDanger, starts.Allies[allies.Count]);
            views[ward] = UnitView.Create(wardLook, "Ward");
            AddChild(views[ward]);
        }

        var beside = new List<Combatant>();
        foreach ((WorldMonster monster, HexCoord start) in helped == 0 ? Enumerable.Empty<(WorldMonster, HexCoord)>() : melee!.Others.Zip(starts.Allies.Skip(allies.Count + (ward is null ? 0 : 1))))
        {
            beside.Add(Enlist(monster, id++, start, isLeader: false, Team.Players));
        }

        // Initiative : celui qui a repéré l'autre joue en premier (§8.1).
        IEnumerable<Combatant> order = heroHasInitiative ? monsters.Prepend(hero) : monsters.Append(hero);
        order = order.SelectMany(c => c == hero ? allies.Select(a => a.Combatant).Prepend(hero).Concat(ward is null ? System.Array.Empty<Combatant>() : new[] { ward }).Concat(beside) : new[] { c });
        var session = new CombatSession(arena, order, Rules.ToRules(), combatRandom)
        {
            // Sous terre, ni vent ni herbe : seules les toiles et les souches brûlent.
            Wind = InDen ? null : (HexDirection)(int)((uint)arenaSeed % 6),
            GrassBurns = !InDen,
            Damp = Weather.DampsFire,
            Rule = OnAFloor ? Outings.RuleOf(_outing!.Way) : ArenaPlaces.RuleOf(place),
            Goal = plan.Ward is null || ward is not null ? plan.Goal : null,
            Waves = waves,
            Master = byCombatant.Select(f => GreatOf(f.Value.Data)?.PlanFor(f.Key.Id) ?? (f.Value.IsMaster ? _dungeon?.Data.PlanFor(f.Key.Id) : null)).FirstOrDefault(p => p is not null),
        };
        if (!dummyFight)
        {
            ScatterFinds(session, hero, LooseFinds(session, hero, place, arenaSeed, cardData), place, arenaSeed, cardData);
            allies.Select(a => a.Combatant).Where(c => c.Ai is null).ToList().ForEach(friend => ScatterFinds(session, friend, 1, place, arenaSeed, cardData));
        }

        WatchTheSky(session);
        // Mémoire des monstres (§9) : un coup préparé qui touche est une leçon pour l'espèce.
        var lessons = new List<string>();
        CountHits(session, hero);
        System.IDisposable memoryWatch = (training ? new MonsterMemory() : _memory).Watch(session, species => lessons.Add(species));

        System.Action<CombatSession>? noteFight = training || _trialPlan is not null ? null : NoteFight(session, hero, fighters, place);
        // Chaque carte jouée compte pour la carrière ; les sorts, pour la magie.
        int casts = 0;
        System.IDisposable careerWatch = session.Events.Subscribe<CardPlayedEvent>(e =>
        {
            if (e.Source == hero && !training)
            {
                casts += e.Card.ManaCost > 0 ? 1 : 0;
                _career.Record(cardData.TryGetValue(e.Card, out CardResource? played) ? played.Family : string.Empty, e.Card);
            }
            else if (e.Card.ManaCost > 0 && allies.FirstOrDefault(a => a.Combatant == e.Source).Member is { Mana: not null } guest)
            {
                guest.Casts++;
            }
        });
        _ = session.Events.Subscribe<WeaponSwappedEvent>(e =>
        {
            if (e.Combatant == hero)
            {
                FirstTime(FirstDeed.Swap);
            }
        });
        MeetSpecies(fighters.Concat(plan.Waves.SelectMany(w => w)));
        LeaveHorse();
        _foughtFrom = _heroView.GlobalPosition;

        ShowArena(display, radius, place, views, session);
        Log.Info(LogCategory, $"Combat engagé dans la dalle {_heroCell} ({place}, rayon {radius}, {fighters.Count} monstre(s){(session.Goal is { } wanted ? $", but {wanted.Kind}" : string.Empty)}, {(heroHasInitiative ? "initiative du héros" : "embuscade")}).");

        _combat = new CombatController
        {
            Name = "Combat",
            PreparationSeconds = preparation,
            Ambushed = !heroHasInitiative && !training,
            Link = ShareFight(session, display, radius, place, arenaSeed, preparation, monsterStarts, allies),
            HelpOffers = helpers.Select(p => new HelpOffer(p.Data.Name, OfferText(p), () => JoinPreparation(p, session, hero, monsterStart, radius, cardData, views, portraits, allies), () => { })),
        };
        if (_guidedSpar && dummyFight)
        {
            _combat.Lesson = new FightLesson();
            _combat.LessonVoice = HildaFace;
        }

        _friendFought = _combat.Link?.Other is not null;
        _combat.PauseAsked += () => _pauseMenu.Open(fighting: true);
        _combat.SoundOfItem = id => _itemsById.GetValueOrDefault(id)?.UseSound;
        _combat.Plead = training || melee is not null ? null : PleaFor(byCombatant, arenaSeed);
        _quiet = 0;
        _combat.Strangers = helped > 0;
        _combat.Reminder = training ? null : TrialReminder;
        if (!training)
        {
            bool sparing = fighters.Any(IsRival) && !_friendFought && !IsGuest;
            _combat.HeroFell += killer =>
            {
                if (!sparing)
                {
                    _deathScreen.Begin(killer.Length > 0 ? $"Vaincu par {killer}" : "Tes blessures ont eu raison de toi", IsFaint);
                }
            };
        }

        if (_probeByHand)
        {
            _combat.Autoplay = false;
        }

        AddChild(_combat);
        _combat.Finished += finished =>
        {
            memoryWatch.Dispose();
            careerWatch.Dispose();
            noteFight?.Invoke(finished);
            UnitView.Settle = SettleOnGround;
            ReturnAllies(allies, finished);
            if (ward is not null)
            {
                views[ward].QueueFree();
            }

            ForgetWaves(finished, byCombatant);
            PartFromHelped(helpedBeasts);
            EndCombat(finished, hero, byCombatant);
        };
        _combat.Portraits = portraits;
        _combat.HeroPortrait = Hero.Portrait;
        SetUpFightFeel(_combat, cardData);
        _combat.CardGains = () => _lastCardGains;
        _combat.OutcomeSigns = () => _outcomeSigns;
        _combat.LeavesLoot = () => _freshHeap?.IsEmpty() == false;
        _combat.OutcomeDetails = finished =>
        {
            string details = _duel is not null ? "Une épreuve : ni butin, ni expérience. Juste ton nom, et ce qu'on en dira." : _fistFight ? "Une bagarre : ni butin, ni expérience. Mais on en parlera." : training ? "Combat d'entraînement : ni fatigue, ni usure, ni expérience." : string.Join("\n", new[] { SettleGoal(finished), SettlePlea(), SettleFugitives(finished, byCombatant), ApplyRewards(finished, hero), string.Join("\n", GrowMagic(hero.Mana ?? 0, casts)), ApplyCombatFatigue(finished, hero), SettleWear(finished, hero), LessonsText(lessons) }.Where(text => text.Length > 0));
            // L'autre joueur a fini en même temps : il n'attend pas qu'on ait lu.
            TellGuestOutcome(allies, finished);
            return details;
        };
        List<HexCoord> startChoices = CombatArenaGenerator.StartChoices(arena, heroStart, monsterStarts, radius);
        _fightMusic = MusicPicker.Fighting(_progress.Level, fighters.Max(m => m.Level), fighters.Count, fighters.Any(m => m.Data.IsBoss || m.LevelBonus > 1));
        _combat.Begin(session, _arenaGrid!, Camera, Hud, views, cardData, startChoices);
        return true;
    }

    /// <summary>Où le combat éclate : sous terre, sur la route, dans des ruines, ou ce que dit la dalle.</summary>
    private ArenaPlace FightPlace(IReadOnlyList<HexCell?> neighbors)
    {
        // « --place=Ruins » : voir un terrain sans le chercher dans le monde (captures).
        if (OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--place=", System.StringComparison.Ordinal)) is { } wanted
            && System.Enum.TryParse(wanted["--place=".Length..], out ArenaPlace forced))
        {
            return forced;
        }

        if (_den is not null)
        {
            return _dungeon?.Data.Style switch
            {
                DenStyle.Garrison => ArenaPlace.Vault,
                DenStyle.Cistern => ArenaPlace.Cistern,
                DenStyle.Quarry => ArenaPlace.Mine,
                _ => ArenaPlace.Cave,
            };
        }

        Vector3 at = Grid.ToLocal(_heroView.GlobalPosition);
        bool road = Grid.Terrain is { } ground && ground.Relief.Sample(new System.Numerics.Vector2(at.X, at.Z)).Road > 0.35f;
        return ArenaPlaces.Of(_map[_heroCell], neighbors, road, _guardedRuin is not null || _ruins.Contains(_heroCell));
    }

    /// <summary>
    /// Remplace le monde par la carte du combat, posée à l'endroit du héros : le monde, le camp
    /// et les monstres qui ne combattent pas sont masqués ; les combattants rejoignent leurs cases.
    /// La couronne de décor autour de la zone de combat se fond dans la nuit.
    /// </summary>
    private void ShowArena(HexMap display, int combatRadius, ArenaPlace place, Dictionary<Combatant, UnitView> views, CombatSession session)
    {
        // Sur la carte de combat, le sol est plat : plus de relief à suivre.
        UnitView.Settle = null;
        HideGroundMark();
        _arenaGrid = new HexGridView { Name = "Arena", TileScale = 1f, Cave = InDen, Paved = place is ArenaPlace.Ruins or ArenaPlace.Vault or ArenaPlace.Cistern };
        AddChild(_arenaGrid);
        _arenaGrid.GlobalPosition = _den?.Arena ?? Grid.CellToWorld(_heroCell);
        Vector3 stood = Grid.ToLocal(_heroView.GlobalPosition);
        Color tone = Grid.InSeason(Grid.Terrain!.GroundTone(new System.Numerics.Vector2(stood.X, stood.Z)));
        // Un sol clair (sable, herbe sèche) avalerait le bleu des cases : on l'assombrit, sans changer sa teinte.
        tone *= Mathf.Min(1f, 0.115f / Mathf.Max(0.001f, tone.Luminance));
        _arenaGrid.GrassTone = InDen ? null : tone;
        _arenaGrid.Build(display);

        var fog = new FogOfWar(display);
        fog.AddAlwaysVisible(display.Coords);
        fog.Reveal(display.Coords);
        fog.Update(HexCoord.Zero, 0);
        _arenaGrid.SetFog(fog);
        _arenaGrid.DarkenBeyond(combatRadius, ArenaDressing);
        if (!InDen)
        {
            ArenaScenery.Sow(_arenaGrid, display, combatRadius, tone, Game.Instance.Settings.Foliage);
            ArenaScenery.Horizon(_arenaGrid, (combatRadius + ArenaDressing) * _arenaGrid.Layout.TileWidth, _atmosphere.Mist, _map[_heroCell].Feature == HexFeature.Trees, (_heroCell.Q * 31) + _heroCell.R);
        }

        Grid.Visible = false;
        _campfire.Visible = false;
        foreach (WorldMonster monster in _monsters)
        {
            monster.View.Visible = false;
        }

        HideWorldLife();
        HideTrail();
        foreach (GatherSpot spot in _gatherSpots.Values)
        {
            spot.View.Visible = false;
        }

        foreach (UnitView carcass in _carcassViews.Values)
        {
            carcass.Visible = false;
        }

        _caravans.ForEach(c => c.View.Show(false));
        if (_lairView is not null)
        {
            _lairView.Visible = false;
        }

        _monsters.ForEach(Calm);

        foreach ((Combatant combatant, UnitView view) in views)
        {
            // Ceux des vagues suivantes attendent leur tour, cachés.
            view.Visible = session.Combatants.Contains(combatant);
            view.Armed = view.Visible;
            view.SnapTo(_arenaGrid.CellToWorld(combatant.Position));
        }

        CameraRig.FollowTarget = null;
        _yawBeforeCombat = CameraRig.Yaw;
        List<Vector3> heroes = views.Where(v => v.Key.Team == Team.Players).Select(v => v.Value.GlobalPosition).ToList();
        List<Vector3> foes = views.Where(v => v.Key.Team != Team.Players && v.Value.Visible).Select(v => v.Value.GlobalPosition).ToList();
        CameraRig.Frame(heroes.Aggregate((a, b) => a + b) / heroes.Count, foes.Aggregate((a, b) => a + b) / foes.Count);
        FilmCamera.Foes = views.Where(v => v.Key.Team != Team.Players).Select(v => v.Value).ToList();
        // « --combat-zoom=8 » (développement) : au ras du terrain, pour juger l'horizon et les coups.
        if (OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--combat-zoom=", System.StringComparison.Ordinal)) is { } zoom)
        {
            CameraRig.ZoomTo(zoom["--combat-zoom=".Length..].ToFloat());
        }

        CameraRig.PanWithMoveKeys = true;
        CameraRig.PanWithArrows = false;
        CameraRig.ScreenLift = 0.1f;
        CameraRig.Tilt = 13f;
        CameraRig.IgnoreHeldKeys();
        // Un grand terrain se regarde d'un peu plus haut.
        if (!OS.GetCmdlineUserArgs().Any(a => a.StartsWith("--combat-zoom=", System.StringComparison.Ordinal)))
        {
            CameraRig.ZoomTo(CombatZoom * (0.6f + (0.08f * combatRadius)));
        }

    }

    /// <summary>Applique le résultat du combat au monde, puis y revient.</summary>
    private void EndCombat(CombatSession session, Combatant hero, Dictionary<Combatant, WorldMonster> byCombatant)
    {
        bool alone = _combat?.Autoplay == true;
        _combat = null;
        Game.Instance.Audio.Muffled = false;
        _engageAllowedAt = _time + EngageCooldown;
        if (_trialPlan is null)
        {
            SpendBelt(session, hero);
        }

        if (_sparring)
        {
            EndSparring(session, hero, byCombatant);
            return;
        }

        KeepDrawn(hero);
        HexCoord fallenAt = _heroCell;
        Vector3 back = InDen ? _foughtFrom : Grid.CellToWorld(_heroCell);
        RememberFight(session, byCombatant);
        LeaveCarcasses(session, byCombatant);
        TakeCores(session, hero, byCombatant);
        foreach ((Combatant combatant, WorldMonster monster) in byCombatant)
        {
            monster.Hp = combatant.Hp;
            if (!combatant.IsAlive || combatant.HasFled)
            {
                // Un mort de moins dans sa population ; un fuyard reviendra quand le héros aura le dos tourné.
                if (!combatant.IsAlive && Bury(monster, withFriend: _friendFought) is { Length: > 0 } fall)
                {
                    Hud.Flash("ALPHA ABATTU", fall, 3.2);
                }

                _monsters.Remove(monster);
                monster.View.QueueFree();
            }
            else if (!_monsters.Contains(monster) && _loneFoes is null)
            {
                // Venu pour ce combat seulement : il repart.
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
        bool spared = SparesHero(session, byCombatant);
        if (session.Outcome == CombatOutcome.Defeat && !spared)
        {
            List<WorldMonster> winners = byCombatant.Where(p => p.Key.IsAlive && !p.Key.HasFled).Select(p => p.Value).ToList();
            if (!RobHero(winners))
            {
                PromoteWinner(winners, "héros", victimIsHero: true);
            }
        }

        if (spared)
        {
            // Elle gagne et s'en va : on se relève où on est tombé, avec une cicatrice et presque plus rien.
            _heroHp = 1;
            _marks.Scar();
            _heroView.QueueFree();
            _heroView = NewHeroView();
            BringHeroBack(back);
        }
        else if (session.Outcome == CombatOutcome.Defeat)
        {
            // La mort (§13) : l'écran de mort cache tout, et le joueur y choisit son retour
            // (WorldController.Death.cs). Si le jeu se ferme avant, la sauvegarde contient le retour gratuit.
            _heroHp = System.Math.Max(1, Mathf.CeilToInt(MaxHeroHp * 0.4f));
            _awaitingReturn = true;
            _marks.Scar();
            FailQuest(session, hero);
            _heroView.QueueFree();
            _heroView = NewHeroView();
            _heroView.GlobalPosition = StandingSpot(_heroCell);
        }
        else
        {
            _heroHp = System.Math.Min(MaxHeroHp, (hero.IsAlive ? hero.Hp : RaisedHp(MaxHeroHp)) + _levelUpHeal);
            if (!hero.IsAlive)
            {
                // L'autre joueur a gagné : il nous relève. Un corps tombé ne se relève pas, il en faut un neuf.
                _heroView.QueueFree();
                _heroView = NewHeroView();
            }

            BringHeroBack(back);
        }

        if (session.Outcome == CombatOutcome.Victory)
        {
            FirstTime(FirstDeed.Hunt);
            if (_dungeon is not null)
            {
                FirstTime(FirstDeed.Dungeon);
            }
        }

        ReturnToWorld();
        RefreshObjective();
        SettleGuardian(session);
        SettleDen(session, byCombatant);
        SettleRoad(session, byCombatant);
        if (byCombatant.Any(p => p.Value.IsQuarry && !p.Key.IsAlive && !p.Key.HasFled) && session.Outcome != CombatOutcome.Defeat)
        {
            FinishHunt();
        }

        SettleExam(session, byCombatant);
        SettleGreat(session, byCombatant);
        SettleRival(session, byCombatant, spared);
        EndLoneFight(session, byCombatant);
        if (session.Outcome == CombatOutcome.Defeat && !spared)
        {
            LoseHaul();
            LeaveDen();
            ChooseReturn(fallenAt);
        }

        // Le gardien d'une ruine laisse tout au même endroit : SettleGuardian s'en est déjà occupé.
        if (SetDownHeap(back) is { } heap)
        {
            RefreshHeaps();
            if (alone)
            {
                TakeWhole(heap);
                RefreshHeaps();
            }
            else if (!MenuOpen)
            {
                OpenHeap(heap);
            }

            SaveNow();
        }
    }

    /// <summary>Où se tenait le héros quand le combat a commencé.</summary>
    private Vector3 _foughtFrom;

    private UnitView NewHeroView()
    {
        UnitView view = UnitView.Create(Hero.Visual!, "Hero");
        view.Footfall += OnHeroFootfall;
        view.ShowThroughWalls(new Color(0.5f, 0.82f, 1f));
        AddChild(view);
        view.SetHeldItems(WornItems(), StowedItems());
        return view;
    }

    private void BringHeroBack(Vector3 at)
    {
        _heroView.Visible = true;
        _heroView.Armed = false;
        _heroView.Scale = Vector3.One;
        _heroView.SnapTo(at);
        _heroView.PlayIdle();
    }

    /// <summary>Range la carte du combat et rend la caméra à l'exploration.</summary>
    private void ReturnToWorld()
    {
        _arenaGrid?.QueueFree();
        _arenaGrid = null;
        Grid.Visible = !InDen;
        _campfire.Visible = !InDen;

        _levelUpHeal = 0;
        CameraRig.FollowTarget = _heroView;
        CameraRig.PanWithMoveKeys = false;
        CameraRig.PanWithArrows = true;
        CameraRig.ScreenLift = 0f;
        CameraRig.Tilt = 0f;
        CameraRig.RestoreYaw(_yawBeforeCombat);
        CameraRig.ZoomTo(InDen ? DenZoom : ExplorationZoom);
        RefreshFog();
        RefreshExplorationHud();
        SaveNow();
    }

    private async void PressKeys(string[] names)
    {
        await ToSignal(GetTree().CreateTimer(2.0), SceneTreeTimer.SignalName.Timeout);
        foreach (string name in names)
        {
            Key key = OS.FindKeycodeFromString(name);
            foreach (bool pressed in new[] { true, false })
            {
                Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = key, Keycode = key, Pressed = pressed });
                await ToSignal(GetTree().CreateTimer(0.12), SceneTreeTimer.SignalName.Timeout);
            }
        }
    }

    private void RefreshExplorationHud()
    {
        RefreshTracking();
        if (_seemsBattered != IsBattered || _seemsAlone != IsWatchOver)
        {
            RefreshObjective();
        }

        string xp = _progress.NextLevelXp is { } next ? $"XP {_progress.Xp} / {next}" : "XP MAX";
        Hud.SetHeroPortrait(Hero.Portrait);
        Hud.ShowSkillPoints(SkillPoints);
        string village = VillageHudText();
        string mana = _magic.Awakened ? $"   ·   MANA {_magic.Mana} / {_magic.MaxMana}" : string.Empty;
        Hud.UpdateHero(Hero.Name, _progress.Level, _heroHp, MaxHeroHp, 0, 0, xp + mana + (village.Length > 0 ? $"\n{village}" : string.Empty));
        Hud.UpdateMana(_magic.Mana, _magic.MaxMana);
        Hud.UpdateBurden(SackKilos, SackCapacity);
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
        FatigueStage after = _stamina.Tire(Mathf.RoundToInt(_stamina.Rules.CombatFatigue(session, hero) * Weather.Effort));
        int cost = staminaBefore - _stamina.Current;
        Log.Info(LogCategory, $"Fatigue du combat : −{cost}, endurance {_stamina.Current} / {_stamina.Max} ({after}).");

        string line = $"Endurance −{cost} ({_stamina.Current} / {_stamina.Max}).";
        if (after > before)
        {
            line += after switch
            {
                FatigueStage.Tired => $"\nFatigue : −{_stamina.Rules.TiredDecisionPointPenalty} PD par tour et marche plus lente.",
                FatigueStage.Weary => "\nGrosse fatigue : des cartes Épuisement encombreront ta main.",
                _ => "\nÉpuisement : tu ne peux plus engager de combat. Seule une nuit dans un vrai lit te remettra d'aplomb.",
            };
        }

        return line;
    }

    /// <summary>Ces cartes du héros, chacune à son niveau, jouées avec cet équipement.</summary>
    private List<CardDefinition> CardsOf(IEnumerable<string> ids, Loadout loadout, Dictionary<CardDefinition, CardResource> cardData)
    {
        var deck = new List<CardDefinition>();
        foreach (string id in ids)
        {
            if (_cardsById.TryGetValue(id, out CardResource? card))
            {
                // Carte d'une arme non portée : « morte », elle encombre la main (§7.1).
                CardDefinition definition = card.ToDefinition(_progress.Card(id).Level, loadout.IsDead(card.Family), TraitOf(id)?.ToTrait());
                Register(card, cardData);
                RegisterStatuses(TraitOf(id)?.Effects, cardData);
                cardData[definition] = card;
                deck.Add(definition);
            }
        }

        return deck;
    }

    /// <summary>Le deck du héros, avec ce que la fatigue y ajoute.</summary>
    private List<CardDefinition> HeroDeck(Dictionary<CardDefinition, CardResource> cardData)
    {
        // À l'essai, une arme se joue avec toutes ses cartes, sans toucher au deck du joueur.
        List<CardDefinition> deck = CardsOf(_trialWeapon?.Cards.Select(c => c.Id) ?? _progress.Deck.Where(id => !IsStance(id)).Concat(CardsAtHand()).Concat(StancesOf(_loadout)), _loadout, cardData);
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
        _outcomeSigns = new List<CombatHud.FightSign>();
        _freshHeap = null;
        if (session.Outcome == CombatOutcome.Defeat)
        {
            Log.Info(LogCategory, "Défaite.");
            return "L'expérience de ce combat est perdue.";
        }

        if (_tutorial.Prove())
        {
            Log.Info(LogCategory, "Formation : une vraie bête vaincue, les leçons sont passées.");
        }

        CombatRewards rewards = CombatRewards.Compute(session, hero, _progress.Rules, XpShares(session, hero));
        Dictionary<string, int> xpBefore = rewards.Cards.Keys.ToDictionary(id => id, id => _progress.Card(id).Xp);
        WeaponExpertise expertiseBefore = ExpertiseOf(hero);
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
            _outcomeSigns.Add(new CombatHud.FightSign(_cardsById.GetValueOrDefault(skillId)?.Illustration, "NOUVELLE CARTE", CardName(skillId), true));
            lines.Add($"[ SYSTÈME ]  Vous avez acquis la compétence {CardName(skillId).ToUpperInvariant()} !\nÀ placer dans le deck au feu de camp.\n");
        }

        lines.AddRange(SearchFragments(session, hero));
        foreach (Combatant slain in session.Combatants.Where(c => c.Team != hero.Team && !c.IsAlive))
        {
            _bestiary.RecordKill(slain.DefinitionId);
        }

        // Un tas commun d'abord ; seule la part du héros entre dans son sac, et compte pour ses quêtes.
        IReadOnlyDictionary<string, int> loot = Loot.Roll(session, hero, _lootDrops.Select(WithNose), new Inventory(), _random);
        if (loot.Count > 0)
        {
            ShareLoot(session, hero, loot, lines);
        }

        LootWeapons(session, hero);
        if (rewards.CharacterXp > 0)
        {
            _outcomeSigns.Add(new CombatHud.FightSign(null, $"+{rewards.CharacterXp} XP", "Ton expérience"));
        }

        if (report.LevelsGained > 0)
        {
            _outcomeSigns.Insert(0, new CombatHud.FightSign(null, $"NIVEAU {_progress.Level}", "Un point de compétence t'attend.", true));
        }

        foreach (CombatHud.CardGain gain in _lastCardGains)
        {
            XpSegment last = gain.Segments[^1];
            bool up = gain.Segments.Any(s => s.LevelUp);
            _outcomeSigns.Add(new CombatHud.FightSign(gain.Art, up ? $"NIV. {(last.LevelUp ? last.Level + 1 : last.Level)}" : $"+{gain.Gained}", gain.Name, up));
        }

        lines.AddRange(AdvanceQuests(session, hero, new Dictionary<string, int>()));
        if (rewards.CharacterXp > 0)
        {
            int shares = XpShares(session, hero);
            lines.Add($"+{rewards.CharacterXp} XP{(shares > 1 ? $"  (partagée à {shares})" : string.Empty)}");
        }

        if (report.LevelsGained > 0)
        {
            // Les PV gagnés avec le niveau s'ajoutent aussi aux PV actuels (appliqué dans EndCombat).
            _levelUpHeal += report.HpGained;
            lines.Add($"NIVEAU {_progress.Level} ATTEINT. PV max +{report.HpGained}.");
            lines.Add($"{(SkillPoints > 1 ? $"{SkillPoints} points" : "1 point")} à placer dans l'arbre de compétences ({InputActions.KeyOf(InputActions.Skills)}).");
            if (_progress.OfferedPowers.Count > 0)
            {
                lines.Add($"Un pouvoir t'attend ({InputActions.KeyOf(InputActions.Skills)}) !");
            }

            int dpGained = _progress.Rules.BonusDecisionPoints(_progress.Level) - _progress.Rules.BonusDecisionPoints(_progress.Level - report.LevelsGained);
            if (dpGained > 0)
            {
                lines.Add($"+{dpGained} PD par tour !");
            }

            if (report.MasteryGained > 0)
            {
                lines.Add($"+{report.MasteryGained} % de dégâts à chaque coup !");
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

        WeaponExpertise expertise = ExpertiseOf(hero);
        if (expertise.Rank > expertiseBefore.Rank)
        {
            lines.Add($"{ItemText.Family(expertise.Family)} : tu passes {ItemText.Expertise(expertise.Rank)}. Parer et enchaîner devient plus facile.");
        }

        lines.AddRange(LearnWeaponCards());
        lines.AddRange(UnlockHybrids());

        return string.Join("\n", lines);
    }

    /// <summary>Mémoire des monstres (§9), par espèce.</summary>
    private MonsterMemory _memory = new();

    /// <summary>Ligne de fin de combat : les espèces qui viennent d'apprendre à se méfier.</summary>
    private string LessonsText(List<string> species)
        => string.Join("\n", species.Distinct().Select(id => $"{MonsterDisplayName(id)} : l'espèce a appris à se méfier de tes coups préparés, et les esquivera désormais."));

    private string MonsterDisplayName(string id)
        => Species.FirstOrDefault(m => m.Id == id)?.Name ?? id;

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
        RegisterStatuses(card.Effects, cardData);
    }

    /// <summary>Les cartes de statut que ces effets peuvent mettre dans une main : il faudra savoir les dessiner.</summary>
    private static void RegisterStatuses(IEnumerable<CardEffectResource>? effects, Dictionary<CardDefinition, CardResource> cardData)
    {
        foreach (CardEffectResource effect in effects ?? Enumerable.Empty<CardEffectResource>())
        {
            if (effect is AddStatusCardEffectResource { StatusCard: { } status })
            {
                Register(status, cardData);
            }
        }
    }
}
