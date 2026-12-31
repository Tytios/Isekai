using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.Cameras;
using Isekai.Presentation.UI;
using Isekai.Presentation.World;
using Isekai.Simulation.AI;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Controls;
using Isekai.Simulation.Feel;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Network;

namespace Isekai.Presentation.Combat;

/// <summary>
/// Joue un combat à l'écran : traduit les clics du joueur en actions de la
/// <see cref="CombatSession"/>, fait jouer l'IA des monstres et anime chaque événement.
/// </summary>
/// <remarks>
/// <para>
/// Principe : la simulation applique les règles instantanément et publie des événements.
/// Ce contrôleur les met en <b>file d'attente</b> et les anime un par un (<see cref="Pump"/>) :
/// l'état logique est donc toujours en avance sur l'écran, et les entrées du joueur sont
/// bloquées tant que la file n'est pas vide. Les valeurs affichées (PV…) sont copiées au
/// moment de l'événement pour que l'animation montre l'état de cet instant-là.
/// </para>
/// <para>
/// Le combat se joue sur le terrain réel : l'extérieur de la zone est assombri et les cases
/// de fuite sont bordées de rouge pâle (notes de conception §8).
/// </para>
/// <para>
/// Temps (§12) : une phase de préparation (choix de la case de départ) précède le premier tour,
/// puis le joueur dispose d'un sablier par tour (<see cref="TurnClock"/>). Le temps ne s'écoule
/// que lorsqu'il a la main : ni pendant les animations, ni pendant le tour des monstres.
/// </para>
/// </remarks>
public partial class CombatController : Node
{
    private const string LogCategory = "Combat";
    private const float WalkSpeed = 3.4f;
    private const double MonsterActionDelay = 0.2;

    // Pendant l'arrêt sur image, le temps du jeu tombe à cette fraction (presque figé).
    private const double HitstopTimeScale = 0.04;

    private static readonly Color DamageColor = new(1f, 0.302f, 0.369f);
    private static readonly Color HitColor = new(1f, 0.97f, 0.92f);
    private static readonly Color PoisonColor = new(0.55f, 0.95f, 0.45f);
    private static readonly Color BlockColor = new(0.498f, 0.816f, 1f);
    private static readonly Color HealColor = new(0.45f, 0.95f, 0.6f);
    private static readonly Color StatusColor = new(0.70f, 0.58f, 1f);
    private static readonly Color InfoColor = new(0.863f, 0.902f, 0.949f);
    private static readonly Color GoldColor = new(1f, 0.784f, 0.341f);
    private static readonly Color FindColor = new(1f, 0.72f, 0.22f, 0.42f);
    /// <summary>La seconde bande d'une mêlée à trois.</summary>
    private static readonly Color RivalsColor = new(1f, 0.86f, 0.52f);
    private static readonly Color AnchorColor = new(1f, 0.72f, 0.22f, 0.75f);
    private static readonly Color ExitColor = new(0.96f, 0.90f, 0.66f, 0.3f);

    /// <summary>Les sorties, quand on pense à fuir : elles sautent aux yeux.</summary>
    private static readonly Color ExitCallColor = new(1f, 0.86f, 0.35f, 0.85f);
    private static readonly Color ReachColor = new(0.247f, 0.663f, 1f, 0.12f);
    private static readonly Color PathColor = new(0.498f, 0.816f, 1f, 0.5f);
    private static readonly Color PlannedPathColor = new(0.247f, 0.663f, 1f, 0.55f);
    private static readonly Color GhostColor = new(0.12f, 0.42f, 1f, 0.62f);
    private static readonly Color StartChoiceColor = new(0.247f, 0.663f, 1f, 0.35f);

    // Couleurs des intentions ennemies (charte : Braise, Améthyste, Halo).
    private static readonly Color IntentAttackColor = new(1f, 0.302f, 0.369f);
    private static readonly Color IntentStatusColor = new(0.69f, 0.56f, 1f);
    private static readonly Color IntentOtherColor = new(0.498f, 0.816f, 1f);
    private static readonly Color RangeColor = new(1f, 0.302f, 0.369f, 0.14f);
    private static readonly Color TargetColor = new(1f, 0.302f, 0.369f, 0.55f);

    private readonly Queue<Func<Task>> _pending = new();
    private readonly List<IDisposable> _subscriptions = new();

    private CombatSession _session = null!;

    /// <summary>Le combat en cours (sondes de test).</summary>
    public CombatSession Session => _session;
    private HexGridView _grid = null!;
    private Camera3D _camera = null!;
    private CombatHud _hud = null!;
    private Combatant _hero = null!;
    private IReadOnlyDictionary<Combatant, UnitView> _views = null!;
    private IReadOnlyDictionary<CardDefinition, CardResource> _cardData = null!;

    private bool _pumping;
    private bool _awaitingPlayer;
    private CardInstance? _selected;

    /// <summary>Case visée d'office (« --demo-aim », captures).</summary>
    private HexCoord? _demoAim;
    private TurnPlanner? _plan;

    // File validée en cours d'exécution : jouée action par action, pour placer les QTE d'enchaînement.
    private TurnPlanner? _runningPlan;
    private UnitView? _ghost;
    private HexCoord? _hovered;
    private Dictionary<HexCoord, int> _reachable = new();
    private Combatant? _turnOwner;
    private int _actionsThisTurn;
    private int _heroTurnDecisionPoints;
    private int _lastHeroRound = -1;
    private TurnClock _clock = null!;
    private int _clockRound = -1;
    private bool _preparing;
    private bool _prepared;
    private Combatant? _killer;
    private double _preparationLeft;
    private IReadOnlyList<HexCoord> _startChoices = Array.Empty<HexCoord>();

    // Option de développement « --autoplay » : le héros est joué par l'IA des monstres, pour
    // vérifier un combat complet automatiquement (captures, recherche de blocages).
    private bool _autoplay = System.Array.Exists(OS.GetCmdlineUserArgs(), a => a is "--autoplay" || a.StartsWith("--probe", System.StringComparison.Ordinal));

    /// <summary>Sondes : rend la main au « joueur » (préparation, propositions d'aide).</summary>
    public bool Autoplay
    {
        get => _autoplay;
        set => _autoplay = value;
    }

    // Ressenti (§4.1).
    private TacticalCamera? _rig;
    private double _baseTimeScale = 1;
    private ulong _hitstopUntil;
    private bool _nextHitHeavy;
    private StrikeSound _strike;

    // Parade en temps réel (§7.11) : temps écoulé depuis l'annonce (temps du jeu), instant de
    // l'impact, appui éventuel. L'animation d'attaque déjà jouée pendant la parade n'est pas rejouée.
    private bool _defenseActive;
    private double _defenseElapsed;
    private ulong _defenseFrameTicks;
    private double? _defensePress;

    // Esquive : possible contre ce coup ? et est-ce elle qu'on a choisie ?
    private bool _canDodge;
    private bool _dodgePressed;
    private Combatant? _skipAttackAnimationOf;

    /// <summary>Réglages du ressenti des coups (arrêt sur image, secousse), à donner avant <see cref="Begin"/>.</summary>
    public ImpactTuning Feel { get; set; } = new();

    /// <summary>Fenêtres de la parade en temps réel (§7.11), à donner avant <see cref="Begin"/>.</summary>
    public DefenseTuning Defense { get; set; } = new();

    /// <summary>Enchaînements du héros et leurs ressources (animation du coup offert), §7.11.</summary>
    public IReadOnlyDictionary<ComboDefinition, ComboResource> ComboData { get; set; } = new Dictionary<ComboDefinition, ComboResource>();

    /// <summary>L'enchaînement peut-il s'afficher dans la file ? (un caché : une fois découvert).</summary>
    public Func<ComboDefinition, bool> ComboKnown { get; set; } = c => !c.Hidden;

    /// <summary>Note un enchaînement réussi ; vrai si c'est une découverte (enchaînement caché).</summary>
    public Func<ComboDefinition, bool> DiscoverCombo { get; set; } = _ => false;

    /// <summary>Remplissage de la jauge d'XP d'une carte (0 à 1), ou <c>null</c> pour une carte sans XP (statut).</summary>
    public Func<CardDefinition, float?> CardXp { get; set; } = _ => null;

    /// <summary>XP gagnée par les cartes, à animer dans l'avis de fin (lu après <see cref="OutcomeDetails"/>).</summary>
    public Func<IReadOnlyList<CombatHud.CardGain>>? CardGains { get; set; }

    /// <summary>L'essentiel de la fin du combat, en images (lu après <see cref="OutcomeDetails"/>).</summary>
    public Func<IReadOnlyList<CombatHud.FightSign>>? OutcomeSigns { get; set; }

    /// <summary>Les vaincus ont laissé quelque chose : le bouton de fin mène au butin.</summary>
    public Func<bool>? LeavesLoot { get; set; }

    /// <summary>Vitesse des animations de combat (1 = normale).</summary>
    public double AnimationSpeed { get; set; } = 1.3;

    /// <summary>Accélération supplémentaire du mode « combat rapide ».</summary>
    public double FastSpeed { get; set; } = 2;

    /// <summary>Le combat est fini et le joueur a fermé l'avis de fin.</summary>
    public event Action<CombatSession>? Finished;

    /// <summary>
    /// Texte ajouté au message de fin (gains d'XP…), fourni par le monde. Appelé une seule fois,
    /// quand le combat se termine.
    /// </summary>
    public Func<CombatSession, string?>? OutcomeDetails { get; set; }

    /// <summary>Portrait de chaque monstre, pour la liste des ennemis (à donner avant <see cref="Begin"/>).</summary>
    public IReadOnlyDictionary<Combatant, Texture2D> Portraits { get; set; } = new Dictionary<Combatant, Texture2D>();

    /// <summary>Portrait du héros pour la barre d'initiative (facultatif).</summary>
    public Texture2D? HeroPortrait { get; set; }

    /// <summary>Le héros vient de tomber (nom de son vainqueur) ; branché, il remplace l'avis de défaite.</summary>
    public event Action<string>? HeroFell;

    /// <summary>Lance le combat. Les vues des combattants doivent déjà être placées sur leurs cases.</summary>
    /// <param name="session">Combat prêt, pas encore commencé.</param>
    /// <param name="grid">Carte du combat.</param>
    /// <param name="camera">Caméra (pour viser les cases à la souris).</param>
    /// <param name="hud">Interface.</param>
    /// <param name="views">Vue de chaque combattant, déjà placée.</param>
    /// <param name="cardData">Données d'affichage des cartes.</param>
    /// <param name="heroStartChoices">Cases de départ que le joueur peut choisir pendant la préparation.</param>
    public void Begin(CombatSession session, HexGridView grid, Camera3D camera, CombatHud hud, IReadOnlyDictionary<Combatant, UnitView> views, IReadOnlyDictionary<CardDefinition, CardResource> cardData, IReadOnlyList<HexCoord> heroStartChoices)
    {
        _clock = new TurnClock(session.Rules.TurnSeconds, session.Rules.MaxTurnSeconds);
        _session = session;
        _grid = grid;
        _camera = camera;
        _hud = hud;
        _views = views;
        _cardData = cardData;
        _hero = Link is { } link ? session.ById(link.HeroId)! : session.Combatants.First(c => c.Ai is null);
        SetUpLink();
        _rig = camera.GetParentOrNull<TacticalCamera>();
        _baseTimeScale = Engine.TimeScale;

        SubscribeToEvents();
        _hud.CardPressed += OnCardPressed;
        _hud.CardDragStarted += OnCardDragStarted;
        _hud.CardDropped += OnCardDropped;
        _hud.EndTurnPressed += OnEndTurnPressed;
        _hud.FleePressed += OnFleePressed;
        _hud.SwapPressed += OnSwapPressed;
        _hud.Foes.Chosen += OnFoeChosen;
        _hud.OrderPressed += OnOrderPressed;
        _hud.PlanSlotPressed += OnPlanSlotPressed;
        _hud.PlanSlotMoved += OnPlanSlotMoved;
        _hud.SetEndTurnText("VALIDER LE TOUR");
        CreateGhost();
        LayFinds();
        _hud.ShowCombat();
        DrawZone();

        Log.Info(LogCategory, $"Début du combat : {string.Join(", ", session.Combatants)}");
        FaceEnemies();
        RefreshSight(reveal: false);
        RefreshLabels();
        RefreshGoal();
        AnnounceRitual();
        Game.Instance.Audio.PlayUi(UiSound.Notice);

        if (Follows)
        {
            // L'autre écran mène : lui seul dira quand le combat commence.
            EnterPreparation(heroStartChoices);
            return;
        }

        // Le mode automatique (tests) saute la préparation, comme un choix sans alternative.
        if (_autoplay || OS.GetCmdlineUserArgs().Contains("--demo-plan=play") || (heroStartChoices.Count <= 1 && _comingOffers.Count == 0) || System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--no-prep") >= 0)
        {
            StartBattle();
        }
        else
        {
            EnterPreparation(heroStartChoices);
        }
    }

    // ───────────────────────────── Visée ─────────────────────────────

    /// <summary>Case choisie au clavier (flèches, Tab) ; un mouvement de la souris reprend la main.</summary>
    private HexCoord? _keyboardCell;
    private Vector2 _keyboardMouse;

    /// <summary>Case visée en ce moment, à la souris ou au clavier.</summary>
    private HexCoord? AimedCell()
    {
        Vector2 mouse = GetViewport().GetMousePosition();
        if (_keyboardCell is { } chosen)
        {
            if (mouse.DistanceTo(_keyboardMouse) < 12f)
            {
                return chosen;
            }

            _keyboardCell = null;
        }

        return PickAt(mouse);
    }

    /// <summary>
    /// Case sous un point de l'écran. On regarde d'abord les corps : la caméra étant inclinée, un
    /// monstre cache la case DERRIÈRE lui, et pointer son corps désignait donc la mauvaise case.
    /// Chaque unité est vue comme une capsule (pieds → tête) projetée à l'écran.
    /// </summary>
    private HexCoord? PickAt(Vector2 screen)
    {
        HexCoord? best = null;
        float bestDistance = float.MaxValue;
        foreach (Combatant unit in View.Combatants.Where(c => c.IsActive && Knows(c)))
        {
            // Une carte offensive en main : les ennemis attirent davantage la visée, le héros plus du tout.
            bool enemy = unit.Team != _hero.Team;
            if (_selected is not null && !enemy)
            {
                continue;
            }

            (Vector2 feet, Vector2 head, float width) = ScreenBody(unit);
            Vector2 closest = Geometry2D.GetClosestPointToSegment(screen, feet, head);
            float distance = screen.DistanceTo(closest);
            float reach = _selected is not null ? width * 1.8f : width;
            if (distance <= reach && distance < bestDistance)
            {
                bestDistance = distance;
                best = unit.Position;
            }
        }

        return best ?? _grid.PickCell(_camera, screen);
    }

    /// <summary>Pieds, tête et demi-largeur (en pixels) d'une unité à l'écran.</summary>
    private (Vector2 Feet, Vector2 Head, float Width) ScreenBody(Combatant unit)
    {
        // Dans l'aperçu, le héros est à la place de son fantôme ; les autres n'ont pas bougé.
        Vector3 ground = _grid.CellToWorld(unit.Position);
        float height = _views[_session.Combatants.First(c => c.Id == unit.Id)].Visual.LabelHeight * 0.8f;
        Vector2 feet = _camera.UnprojectPosition(ground);
        Vector2 side = _camera.UnprojectPosition(ground + _camera.GlobalBasis.X * 0.55f);
        return (feet, _camera.UnprojectPosition(ground + Vector3.Up * height), feet.DistanceTo(side));
    }

    /// <summary>Bout de la flèche : la poitrine de la cible visée, ou rien (la flèche suit alors la souris).</summary>
    private (Vector2 Point, bool Valid)? AimPoint()
    {
        if (_selected is not { } card || _plan is null || _hovered is not { } cell || OccupantInView(cell) is not { } target || target == _plan.Ghost)
        {
            return null;
        }

        (Vector2 feet, Vector2 head, _) = ScreenBody(target);
        return (feet.Lerp(head, 0.55f), TargetsOf(card).Contains(target));
    }

    /// <summary>
    /// Combat au clavier : 1 à 9 choisit une carte, Page précédente et suivante passent de carte en carte, Tab d'ennemi en ennemi, les flèches
    /// déplacent le curseur de case, Entrée valide, Retour arrière retire la dernière action.
    /// </summary>
    private bool HandleKeyboard(InputEvent inputEvent)
    {
        if (inputEvent is not InputEventKey { Pressed: true } key)
        {
            return false;
        }

        if (!_preparing && _plan is { } plan && key.PhysicalKeycode is >= Key.Key1 and <= Key.Key9)
        {
            int index = (int)(key.PhysicalKeycode - Key.Key1);
            if (key.ShiftPressed)
            {
                // Maj + numéro : cette action de la file passe un cran plus tôt.
                OnPlanSlotMoved(index, index - 1);
                return true;
            }

            IReadOnlyList<CardInstance> hand = plan.Ghost.Cards.Playable.ToList();
            if (index < hand.Count && View.CanPlay(plan.Ghost, hand[index]))
            {
                OnCardPressed(hand[index]);
                if (_selected is { } card && TargetsOf(card).OrderBy(t => t.Position.DistanceTo(plan.Ghost.Position)).FirstOrDefault() is { } first)
                {
                    AimAt(first.Position);
                }
            }
            else
            {
                Game.Instance.Audio.PlayUi(UiSound.Error);
            }

            return true;
        }

        if (inputEvent.IsActionPressed(InputActions.Deck))
        {
            OpenDeck();
            return true;
        }

        if (!_preparing && _plan is not null && inputEvent.IsActionPressed(InputActions.SwapWeapon))
        {
            OnSwapPressed();
            return true;
        }

        if (!_preparing && _plan is not null && HandleOrderKey(key.PhysicalKeycode))
        {
            return true;
        }

        if (!_preparing && _plan is not null && key.PhysicalKeycode == Key.Tab)
        {
            List<Combatant> targets = (_selected is { } card ? TargetsOf(card) : KnownFoes(View, _plan.Ghost)).OrderBy(t => t.Id).ToList();
            if (targets.Count > 0)
            {
                int current = targets.FindIndex(t => t.Position == _hovered);
                Combatant chosen = targets[(current + 1) % targets.Count];
                AimAt(chosen.Position);
                if (!IsOnScreen(_grid.CellToWorld(chosen.Position)))
                {
                    LookAt(_session.ById(chosen.Id)!);
                }
            }

            return true;
        }

        if (!_preparing && key.PhysicalKeycode is Key.Pageup or Key.Pagedown)
        {
            TurnCards(key.PhysicalKeycode == Key.Pageup ? -1 : 1);
            return true;
        }

        if (key.PhysicalKeycode is Key.Enter or Key.KpEnter)
        {
            if (_hovered is { } cell)
            {
                if (_preparing)
                {
                    OnPreparationClick(cell);
                }
                else
                {
                    OnCellClicked(cell);
                }
            }

            return true;
        }

        if (!_preparing && key.PhysicalKeycode == Key.Backspace)
        {
            CancelSelection();
            return true;
        }

        Vector2 direction = key.PhysicalKeycode switch
        {
            Key.Left => Vector2.Left,
            Key.Right => Vector2.Right,
            Key.Up => Vector2.Up,
            Key.Down => Vector2.Down,
            _ => Vector2.Zero,
        };
        if (direction == Vector2.Zero)
        {
            return false;
        }

        // La case voisine qui se trouve le plus dans cette direction À L'ÉCRAN (la caméra tourne).
        HexCoord from = _hovered is { } aimed && _session.Arena.Contains(aimed) ? aimed : Shown.Position;
        Vector2 origin = _camera.UnprojectPosition(_grid.CellToWorld(from));
        HexCoord next = from.Neighbors().Where(_session.Arena.Contains)
            .OrderByDescending(c => (_camera.UnprojectPosition(_grid.CellToWorld(c)) - origin).Normalized().Dot(direction))
            .DefaultIfEmpty(from)
            .First();
        AimAt(next);
        return true;
    }

    /// <summary>Ce que les boutons d'une manette veulent dire en ce moment ; <c>null</c> : une fenêtre est ouverte.</summary>
    public PadContext? PadContext => DeckOpen ? null
        : _defenseActive ? Isekai.Simulation.Controls.PadContext.Defend
        : _preparing && HasOffer ? Isekai.Simulation.Controls.PadContext.Offer
        : _preparing || _awaitingPlayer ? Isekai.Simulation.Controls.PadContext.Fight
        : null;

    /// <summary>
    /// Page précédente ou suivante : passe d'une carte jouable à l'autre. Une carte sur soi est seulement choisie,
    /// et vise le héros : c'est la validation qui la joue.
    /// </summary>
    private void TurnCards(int by)
    {
        if (_plan is not { } plan)
        {
            return;
        }

        List<CardInstance> cards = plan.Ghost.Cards.Playable.Where(c => View.CanPlay(plan.Ghost, c)).ToList();
        if (cards.Count == 0)
        {
            Game.Instance.Audio.PlayUi(UiSound.Error);
            return;
        }

        int now = _selected is null ? -1 : cards.IndexOf(_selected);
        CardInstance card = cards[now < 0 ? (by > 0 ? 0 : cards.Count - 1) : Mathf.PosMod(now + by, cards.Count)];
        _selected = card;
        Combatant? target = card.Definition.Targeting == CardTargeting.Self ? plan.Ghost
            : TargetsOf(card).OrderBy(t => t.Position.DistanceTo(plan.Ghost.Position)).FirstOrDefault();
        if (target is not null)
        {
            AimAt(target.Position);
        }

        Game.Instance.Audio.PlayUi(UiSound.Hover);
        RefreshPlayerUi();
    }

    private static string ConfirmHint => InputActions.OnPad ? Game.Instance.Pad.NameOf(Isekai.Simulation.Controls.PadContext.Fight, PadOrder.Aim) : InputActions.KeyName(Key.Enter);

    private void AimAt(HexCoord cell)
    {
        _keyboardCell = cell;
        _keyboardMouse = GetViewport().GetMousePosition();
    }

    private void FaceEnemies()
    {
        foreach (Combatant combatant in _session.Combatants)
        {
            Combatant nearestEnemy = _session.EnemiesOf(combatant).OrderBy(e => e.Position.DistanceTo(combatant.Position)).First();
            _views[combatant].FaceTowards(_grid.CellToWorld(nearestEnemy.Position));
        }
    }

    /// <summary>Fantôme du héros (§7.10) : même modèle, translucide, caché tant que la file ne le déplace pas.</summary>
    private void CreateGhost()
    {
        UnitView heroView = _views[_hero];
        _ghost = UnitView.Create(heroView.Visual, "HeroGhost");
        heroView.GetParent().AddChild(_ghost);
        _ghost.MakeGhost(GhostColor);
        _ghost.Visible = false;
    }

    private void StartBattle()
    {
        SettleOffers(all: !_prepared);
        _started = true;
        _session.Start();
        _hud.Flash("COMBAT", RoomNotice(), _session.Rule == RoomRule.None ? 1.4 : 3.2);
        Pump();
    }

    // ───────────────────────────── Préparation ─────────────────────────────

    private void EnterPreparation(IReadOnlyList<HexCoord> choices)
    {
        _preparing = true;
        _prepared = true;
        _startChoices = choices;
        _preparationLeft = PreparationSeconds ?? _session.Rules.PreparationSeconds;
        _hud.SetEndTurnText("PRÊT");
        _hud.SetActions(canEndTurn: true);
        _hud.SetHand(Array.Empty<CombatHud.HandCard>(), interactive: false);
        _hud.Flash(Ambushed ? "ATTAQUE SURPRISE" : "PRÉPARATION", Ambushed ? "Ils joueront les premiers. Choisis ta case de départ." : "Choisis ta case de départ.");
        RefreshEnemies();
        RefreshPreparationUi();
    }

    private void RefreshPreparationUi()
    {
        if (_ready)
        {
            _grid.SetHintOverlay(Array.Empty<(HexCoord, Color)>());
            _hud.SetHint(Link?.Other is { } other && !_otherReady ? $"En attente de {other.Name}…" : string.Empty);
            return;
        }

        var hints = _startChoices.Select(c => (c, c == _hero.Position ? PathColor : StartChoiceColor)).ToList();
        _grid.SetHintOverlay(hints);
        _grid.SetHighlight(_hovered);
        _hud.SetHint($"Préparation : clique sur une case bleue pour choisir ton départ.   ·   {InputActions.KeyOf(InputActions.EndTurn)} ou PRÊT : commencer.{(_otherReady && Partner is { } waiting ? $"   ·   {waiting.Name} t'attend." : string.Empty)}");
        _hud.SetTimer("PRÉPARATION", _preparationLeft);
    }

    private void OnPreparationClick(HexCoord cell)
    {
        if (cell == _hero.Position || _ready)
        {
            return;
        }

        if (Follows && _startChoices.Contains(cell) && _session.Combatants.All(c => c.Position != cell))
        {
            // Celui qui mène vérifie que la case est libre, et la réponse déplace le héros.
            Game.Instance.Audio.PlayUi(UiSound.Select);
            Link!.Send(new FightAskMessage(new PlaceStep(_hero.Id, cell.Q, cell.R)));
            return;
        }

        if (!Follows && _startChoices.Contains(cell) && _session.TryPlaceBeforeStart(_hero, cell))
        {
            Game.Instance.Audio.PlayUi(UiSound.Select);
            _placed = true;
            _views[_hero].SnapTo(_grid.CellToWorld(cell));
            FaceEnemies();
            RefreshPreparationUi();
        }
        else
        {
            Game.Instance.Audio.PlayUi(UiSound.Error);
        }
    }

    private void FinishPreparation(bool force = false)
    {
        if (!_preparing || (_ready && !force) || LessonHolds())
        {
            return;
        }

        if (Follows || (!force && Partner is not null && !_otherReady))
        {
            // On commence ensemble : quand les deux sont prêts, ou au bout du temps.
            _ready = true;
            _hud.SetActions(canEndTurn: false);
            Link!.Send(new FightReadyMessage());
            RefreshPreparationUi();
            return;
        }

        LeavePreparation();
        StartBattle();
    }

    private void LeavePreparation()
    {
        _preparing = false;
        _hud.SetEndTurnText("VALIDER LE TOUR");
        _hud.SetTimer(null);
        Log.Info(LogCategory, $"Préparation terminée : départ en {_hero.Position}.");
    }

    // ───────────────────────────── Temps ─────────────────────────────

    /// <summary>Fait couler la préparation ou le sablier du tour ; à zéro, on passe à la suite.</summary>
    private void TickTime(double delta)
    {
        if (Lesson is not null)
        {
            // Une leçon n'a pas de sablier.
            _hud.SetTimer(null);
            return;
        }

        if (_preparing)
        {
            _preparationLeft -= delta;
            TickOffers(delta);
            _hud.SetTimer("PRÉPARATION", Math.Max(0, _preparationLeft));
            if (_preparationLeft <= 0 && !(Follows && _ready))
            {
                FinishPreparation(force: true);
            }

            return;
        }

        if (!_clock.IsRunning)
        {
            return;
        }

        // Le sablier reste affiché pendant les animations du tour, mais ne coule que si le joueur a la main.
        bool expired = _awaitingPlayer && _clock.Tick(delta);
        _hud.SetTimer("TON TOUR", _clock.Remaining);
        if (expired)
        {
            Log.Info(LogCategory, "Temps écoulé : fin du tour.");
            Game.Instance.Audio.PlayUi(UiSound.Error);
            _hud.Flash("TEMPS ÉCOULÉ", "Ton tour se termine.");
            OnEndTurnPressed();
        }
    }

    public override void _Process(double delta)
    {
        UpdateTimeScale();
        TickFoes();
        TickLesson();
        if (_preparing)
        {
            HexCoord? cell = AimedCell();
            if (cell != _hovered)
            {
                _hovered = cell;
                _grid.SetHighlight(_hovered);
            }
        }

        TickTime(delta);
        TakeStepsWhilePlanning();
        if (!_awaitingPlayer)
        {
            return;
        }

        // Survol recalculé à chaque image : la caméra peut bouger sans que la souris bouge.
        HexCoord? hovered = _demoAim ?? AimedCell();
        if (hovered != _hovered)
        {
            _hovered = hovered;
            RefreshPlayerUi();
        }

        _hud.SetAim(AimPoint());
    }

    public override void _UnhandledInput(InputEvent inputEvent)
    {
        bool dodge = _canDodge && inputEvent.IsActionPressed(InputActions.Dodge);
        if (_defenseActive && (dodge || inputEvent.IsActionPressed(InputActions.React)))
        {
            // Pendant l'annonce, un appui nerveux ne compte pas contre lui.
            if (_defenseElapsed < 0)
            {
                GetViewport().SetInputAsHandled();
                return;
            }

            // Un seul geste compte : le premier.
            _dodgePressed = _defensePress is null ? dodge : _dodgePressed;
            // Instant exact de l'appui : temps de la dernière image + ce qui s'est écoulé depuis.
            _defensePress ??= _defenseElapsed + (Time.GetTicksUsec() - _defenseFrameTicks) / 1_000_000.0 * Engine.TimeScale;
            GetViewport().SetInputAsHandled();
            return;
        }

        if (inputEvent.IsActionPressed(InputActions.CombatSpeed))
        {
            // Le geste se juge au relâché : bref, il change le réglage ; tenu, il a déjà fait accélérer.
            _rushSince = inputEvent.IsEcho() ? _rushSince : Time.GetTicksMsec();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (inputEvent.IsActionReleased(InputActions.CombatSpeed) && _rushSince is { } since)
        {
            _rushSince = null;
            if (Time.GetTicksMsec() - since < RushHoldMs)
            {
                ToggleFastCombat();
            }

            GetViewport().SetInputAsHandled();
            return;
        }

        if (inputEvent.IsActionPressed(InputActions.Cancel) && !(_preparing && HasOffer))
        {
            EscapeOrPause(inputEvent);
            GetViewport().SetInputAsHandled();
            return;
        }

        if (_preparing && HandleOfferKey(inputEvent))
        {
            GetViewport().SetInputAsHandled();
            return;
        }

        if ((_preparing || _awaitingPlayer) && HandleKeyboard(inputEvent))
        {
            GetViewport().SetInputAsHandled();
            return;
        }

        if (_preparing)
        {
            if (inputEvent is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } && _hovered is { } chosen)
            {
                OnPreparationClick(chosen);
                GetViewport().SetInputAsHandled();
            }
            else if (inputEvent.IsActionPressed(InputActions.EndTurn))
            {
                FinishPreparation();
                GetViewport().SetInputAsHandled();
            }

            return;
        }

        if (!_awaitingPlayer)
        {
            return;
        }

        if (inputEvent is InputEventMouseButton { Pressed: true } mouse)
        {
            if (mouse.ButtonIndex == MouseButton.Left && _hovered is { } cell)
            {
                OnCellClicked(cell);
                GetViewport().SetInputAsHandled();
            }
            else if (mouse.ButtonIndex == MouseButton.Right)
            {
                CancelSelection();
                GetViewport().SetInputAsHandled();
            }
        }
        else if (inputEvent.IsActionPressed(InputActions.EndTurn))
        {
            OnEndTurnPressed();
            GetViewport().SetInputAsHandled();
        }
    }

    // ───────────────────────────── Boucle principale ─────────────────────────────

    /// <summary>
    /// Anime les événements en attente, puis fait jouer les monstres jusqu'au tour du joueur
    /// (ou la fin du combat). Une seule boucle tourne à la fois.
    /// </summary>
    private async void Pump()
    {
        if (_pumping)
        {
            return;
        }

        _pumping = true;
        _awaitingPlayer = false;
        ShutDeck();
        _grid.SetHintOverlay(Array.Empty<(HexCoord, Color)>());
        if (_ghost is not null)
        {
            _ghost.Visible = false;
        }

        HideFoeGhosts();
        _pointing = false;
        RefreshOrders();
        _hud.SetPlan(Array.Empty<CombatHud.PlanSlot>(), 0, visible: false);
        _hud.SetHint(string.Empty);
        _hud.LowerHand(true);
        _grid.SetHighlight(null);
        _hud.SetActions(false, null);
        RefreshHand(interactive: false);

        try
        {
            while (true)
            {
                await PlayPendingEvents();
                RefreshLabels();
                if (_left)
                {
                    Close();
                    return;
                }

                if (_runningPlan is { } running)
                {
                    await PlayNextPlannedAction(running);
                    continue;
                }

                if (_session.IsOver)
                {
                    _clock.EndTurn();
                    _hud.SetTimer(null);
                    ShowOutcome();
                    return;
                }

                if (Follows)
                {
                    if (!await Follow())
                    {
                        return;
                    }

                    continue;
                }

                Combatant current = _session.Current!;
                if (current != _turnOwner)
                {
                    // Le tour du héros vient de finir : son temps restant part dans le sablier.
                    if (_turnOwner == _hero)
                    {
                        _clock.EndTurn();
                        _hud.SetTimer(null);
                    }

                    _turnOwner = current;
                    _actionsThisTurn = 0;
                }

                if (Partner is not null && current.Ai is null && (_autoplay || !_session.CanAct(_hero) || _submittedRound == _session.Round))
                {
                    await PlayTogether();
                    continue;
                }

                if (current == _hero && !_autoplay)
                {
                    StartHourglass();
                }

                if (current.Ai is null && !_autoplay)
                {
                    EnterPlayerInput();
                    return;
                }

                await Wait(MonsterActionDelay);
                if (Plead is { } plead && !_autoplay && Partner is null && _session.CanPlead(current))
                {
                    // Une seule fois : refusé, il se battra jusqu'au bout.
                    Plead = null;
                    if (await plead(current) && IsInstanceValid(this) && IsInsideTree() && _session.TrySpare(current))
                    {
                        continue;
                    }

                    if (!IsInstanceValid(this) || !IsInsideTree())
                    {
                        return;
                    }
                }

                // Un ennemi rusé pèse beaucoup de coups : à côté, sinon l'image s'arrête. À deux, les messages de l'autre joueur
                // peuvent changer le combat entre-temps : là, on réfléchit sur place.
                CombatDecision decision = Partner is null ? await Task.Run(() => MonsterBrain.Decide(_session, current)) : MonsterBrain.Decide(_session, current);
                if (!IsInstanceValid(this) || !IsInsideTree())
                {
                    return;
                }

                if ((!_autoplay || DemoReaction(Defense).Active) && IsParryable(current, decision, _hero))
                {
                    _session.SetDefense(_hero, await RunDefense(current, decision.Card!.Definition));
                }
                else if (Lesson is not null && current.Team != _hero.Team && decision.Target == _hero)
                {
                    // Frappé sans s'être mis en garde : la leçon ne tourne pas en rond pour autant.
                    Lesson.Judge(parried: false);
                }
                else if (Partner is { } other && IsParryable(current, decision, other))
                {
                    _session.SetDefense(other, await AskDefense(current, decision, other));
                }

                bool done = !MonsterBrain.Execute(_session, current, decision);
                if ((done || ++_actionsThisTurn >= MonsterBrain.MaxActionsPerTurn) && _session.Current == current && !_session.IsOver)
                {
                    _session.EndTurn(current);
                }
            }
        }
        catch (Exception exception)
        {
            Log.Error(LogCategory, $"Erreur dans la boucle de combat : {exception}");
        }
        finally
        {
            _pumping = false;
        }
    }

    /// <summary>Le sablier du tour, une fois par tour de table.</summary>
    private void StartHourglass()
    {
        if (_clockRound != _session.Round)
        {
            _clockRound = _session.Round;
            _clock.EndTurn();
            _clock.StartTurn();
        }
    }

    private async Task PlayPendingEvents()
    {
        RefreshSight(reveal: true);
        while (_pending.Count > 0)
        {
            await _pending.Dequeue()();
        }

        RefreshSight(reveal: false);
    }

    private void EnterPlayerInput()
    {
        if (_session.Round != _lastHeroRound)
        {
            _lastHeroRound = _session.Round;
            _heroTurnDecisionPoints = _hero.DecisionPoints;
        }

        Log.Info(LogCategory, $"À toi de jouer (t={Time.GetTicksMsec()} ms).");
        _hud.LowerHand(false);
        KeepFoesInSight();
        DemoGround();
        // File vide, le fantôme part de la vraie position (§7.10).
        _plan = new TurnPlanner(_session, _hero);
        _awaitingPlayer = true;
        _hovered = AimedCell();
        _selected = null;
        string[] args = OS.GetCmdlineUserArgs();
        if (System.Array.IndexOf(args, "--demo-plan") >= 0 || System.Array.IndexOf(args, "--demo-plan=play") >= 0)
        {
            ComposeDemoPlan(_plan);
        }

        // « --demo-plan=play » valide aussi le tour : un combat complet se joue par la file.
        if (System.Array.IndexOf(args, "--demo-plan=play") >= 0)
        {
            GetTree().CreateTimer(1.0).Timeout += OnEndTurnPressed;
        }

        RefreshPlan();
        RefreshOther();
        // « --demo-aim » : au contact, une attaque choisie, et la flèche posée sur l'ennemi (captures).
        if (System.Array.IndexOf(args, "--demo-aim") >= 0)
        {
            ComposeDemoPlan(_plan, strikes: false);
            _selected = _plan.Ghost.Cards.Hand.Where(c => c.Definition.Kind == CardKind.Attack && c.Definition.Targeting != CardTargeting.Self).OrderByDescending(c => TargetsOf(c).Any()).FirstOrDefault();
            _hovered = _demoAim = _session.EnemiesOf(_hero).OrderBy(e => e.Position.DistanceTo(_plan.Ghost.Position)).FirstOrDefault()?.Position;
            if (_selected is null || !TargetsOf(_selected).Any())
            {
                // Personne à portée : on le laisse venir.
                GetTree().CreateTimer(0.5).Timeout += OnEndTurnPressed;
            }

            RefreshPlan();
        }

        // « --demo-stance=Ready_Heavy » : la posture du héros, pour la voir de près (captures).
        if (System.Array.Find(args, a => a.StartsWith("--demo-stance=", System.StringComparison.Ordinal)) is { } stance)
        {
            _views[_hero].Posture = stance["--demo-stance=".Length..];
        }

        // « --fight-deck » (développement, captures) : le deck s'ouvre dès le premier tour.
        if (System.Array.IndexOf(args, "--fight-deck") >= 0)
        {
            OpenDeck();
        }
    }

    /// <summary>
    /// Option de développement « --demo-plan » : compose un tour type (s'approcher de l'ennemi le
    /// plus proche, puis frapper) pour vérifier la file et le fantôme sur une capture.
    /// </summary>
    private void ComposeDemoPlan(TurnPlanner plan, bool strikes = true)
    {
        Combatant? enemy = _session.EnemiesOf(_hero).OrderBy(e => e.Position.DistanceTo(_hero.Position)).FirstOrDefault();
        if (enemy is null)
        {
            return;
        }

        HexCoord? spot = plan.Projected.ReachableCells(plan.Ghost).Keys
            .Where(c => c.DistanceTo(enemy.Position) == 1)
            .OrderBy(c => c.DistanceTo(_hero.Position))
            .Cast<HexCoord?>()
            .FirstOrDefault();
        if (spot is { } cell && cell != _hero.Position)
        {
            plan.TryAddMove(cell);
        }

        if (!strikes)
        {
            return;
        }

        // « --demo-swap » : le tour type passe aussi par l'arme du dos (captures).
        if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--demo-swap") >= 0)
        {
            plan.TryAddSwap();
        }

        // Un enchaînement connu d'abord, si la main le permet (pour voir son QTE) ; « --hold-press » : jamais, pour voir le coup appuyé.
        foreach (ComboDefinition combo in _hero.Combos.Where(_ => !OS.GetCmdlineUserArgs().Contains("--hold-press")))
        {
            List<CardInstance?> sequence = combo.Sequence.Select(id => plan.Ghost.Cards.Playable.FirstOrDefault(c => c.Definition.Gesture == id)).ToList();
            if (sequence.All(c => c is not null) && sequence.Distinct().Count() == sequence.Count)
            {
                foreach (CardInstance card in sequence.OfType<CardInstance>())
                {
                    plan.TryAddCard(card, card.Definition.Targeting == CardTargeting.Self ? null : enemy);
                }

                break;
            }
        }

        foreach (CardInstance card in plan.Ghost.Cards.Hand.ToList())
        {
            if (card.Definition.Kind == CardKind.Attack)
            {
                plan.TryAddCard(card, enemy);
            }
        }
    }

    // ───────────────────────────── Composition du tour (§7.10) ─────────────────────────────

    // Pendant la composition, tout se lit dans l'aperçu : la position du fantôme, ses PD, sa main.
    private CombatSession View => _plan?.Projected ?? _session;

    private Combatant Shown => _plan?.Ghost ?? _hero;

    private void OnCardPressed(CardInstance card)
    {
        if (!_awaitingPlayer || _plan is null)
        {
            return;
        }

        if (card.Definition.Targeting == CardTargeting.Self)
        {
            _selected = null;
            Queue(_plan.TryAddCard(card, null));
            return;
        }

        _selected = _selected == card ? null : card;
        RefreshPlayerUi();
    }

    /// <summary>Glisser une carte la sélectionne (sauf une carte sur soi, ajoutée au lâcher).</summary>
    private void OnCardDragStarted(CardInstance card)
    {
        if (_awaitingPlayer && card.Definition.Targeting != CardTargeting.Self && _selected != card)
        {
            _selected = card;
            RefreshPlayerUi();
        }
    }

    /// <summary>Carte lâchée sur le terrain : ajoutée à la file sur la case visée (ou sur soi).</summary>
    private void OnCardDropped(CardInstance card, Vector2 screenPosition)
    {
        if (!_awaitingPlayer)
        {
            return;
        }

        if (card.Definition.Targeting == CardTargeting.Self)
        {
            _selected = null;
            OnCardPressed(card);
            return;
        }

        _selected = card;
        if (PickAt(screenPosition) is { } cell)
        {
            OnCellClicked(cell);
        }
        else
        {
            CancelSelection();
        }
    }

    private void OnCellClicked(HexCoord cell)
    {
        if (_plan is null)
        {
            return;
        }

        if (PointAt(cell))
        {
            return;
        }

        Combatant? occupant = OccupantInView(cell);

        if (_selected is { } card)
        {
            _selected = null;
            if (card.Definition.Targeting == CardTargeting.Self)
            {
                Queue(occupant == _plan.Ghost && _plan.TryAddCard(card, null));
                return;
            }

            if (occupant is not null && occupant != _plan.Ghost && _plan.TryAddCard(card, _plan.Real(occupant)))
            {
                Queue(true);
            }
            else
            {
                Game.Instance.Audio.PlayUi(UiSound.Cancel);
                RefreshPlayerUi();
            }

            return;
        }

        if (cell == _plan.Ghost.Position)
        {
            return;
        }

        if (occupant is null && _plan.TryAddTopple(cell))
        {
            Queue(true);
            return;
        }

        Walk(cell);
    }

    /// <summary>Retour sonore et rafraîchissement après une tentative d'ajout à la file.</summary>
    private void Queue(bool added)
    {
        Game.Instance.Audio.PlayUi(added ? UiSound.Select : UiSound.Error);
        RefreshPlan();
    }

    private void OnPlanSlotPressed(int index)
    {
        if (!_awaitingPlayer || _plan is null)
        {
            return;
        }

        _plan.RemoveAt(index);
        _selected = null;
        RefreshPlan();
    }

    /// <summary>Valide le tour : la file se joue sur le vrai combat, puis le tour passe (§7.10).</summary>
    private void OnEndTurnPressed()
    {
        if (_preparing)
        {
            FinishPreparation();
            return;
        }

        if (!_awaitingPlayer || _plan is null || LessonHolds())
        {
            return;
        }

        if (Follows || Partner is not null)
        {
            Submit(_plan);
        }
        else
        {
            // La boucle principale joue la file action par action (QTE d'enchaînement entre deux).
            _runningPlan = _plan;
        }

        _plan = null;
        _selected = null;
        Pump();
    }

    /// <summary>Appuie sur FUIR (contrôles automatiques).</summary>
    public void PressFlee() => OnFleePressed();

    /// <summary>FUIR n'existe que sur une sortie. Appuyer encore y renonce.</summary>
    private void OnFleePressed()
    {
        if (!_awaitingPlayer || _plan is not { } plan)
        {
            return;
        }

        _selected = null;
        if (plan.Flees)
        {
            plan.RemoveAt(plan.Actions.ToList().FindIndex(a => a is PlannedFlee));
            Queue(true);
        }
        else
        {
            Queue(plan.TryAddFlee());
        }
    }

    /// <summary>Le bouton FUIR, si le fantôme se tient sur une sortie ; sinon rien.</summary>
    private CombatHud.FleeButton? FleeOffer()
    {
        if (Lesson is not null || _plan is not { } plan || !plan.Projected.ExitCells.Contains(plan.Ghost.Position))
        {
            return null;
        }

        bool able = plan.Flees || (!plan.TurnEnds && plan.Ghost.DecisionPoints >= CombatSession.FleeCost);
        return new CombatHud.FleeButton(able, plan.Flees);
    }

    /// <summary>Change d'arme dans la file ; appuyer encore y renonce.</summary>
    private void OnSwapPressed()
    {
        if (!_awaitingPlayer || _plan is null)
        {
            return;
        }

        _selected = null;
        int planned = _plan.Actions.ToList().FindIndex(a => a is PlannedSwap);
        if (planned >= 0)
        {
            _plan.RemoveAt(planned);
            Queue(true);
            return;
        }

        Queue(_plan.TryAddSwap());
    }

    /// <summary>Le bouton « changer d'arme » : l'arme du dos, son prix, et ce qu'on aurait en main.</summary>
    private CombatHud.SwapButton? SwapOffer()
    {
        if (_plan is null || Shown.Reserve is not { } reserve)
        {
            return null;
        }

        bool planned = _plan.Actions.Any(a => a is PlannedSwap);
        string cards = string.Join(", ", reserve.Cards.Hand.Select(c => c.Definition.Name));
        string gesture = Shown.HasFlourished || reserve.Flourish == Flourish.None ? string.Empty : $"\nUne fois par combat : {FlourishText(reserve.Flourish)}.";
        return new CombatHud.SwapButton(
            planned ? "GARDER SON ARME" : $"{reserve.Name.ToUpperInvariant()}  ·  {_session.SwapCostOf(Shown)} PD",
            planned ? "Renonce au changement d'arme." : $"Sort l'arme de ton dos ({InputActions.KeyOf(InputActions.SwapWeapon)}), une fois par tour. Ta prochaine attaque de ce tour fait {_session.Rules.MomentumDamage + _hero.Perks.Momentum} dégâts de plus.{gesture}\nSes cartes : {cards}.",
            planned || View.CanSwapWeapon(Shown));
    }

    /// <summary>Clic droit / Échap : annule la carte choisie, sinon retire la dernière action.</summary>
    /// <summary>
    /// Échap : lâche la carte tenue ; les mains vides, met le jeu en pause (demande de l'auteur, 30/12/2026). Une action
    /// prévue se retire au clic droit, ou sur la manette avec le bouton de retour.
    /// </summary>
    private void EscapeOrPause(InputEvent pressed)
    {
        if (_awaitingPlayer && !_preparing && (_pointing || _selected is not null || pressed is InputEventJoypadButton { ButtonIndex: not JoyButton.Start }))
        {
            CancelSelection();
            return;
        }

        PauseAsked?.Invoke();
    }

    /// <summary>Le joueur veut la pause.</summary>
    public event Action? PauseAsked;

    private void CancelSelection()
    {
        if (_pointing)
        {
            _pointing = false;
            RefreshPlayerUi();
            return;
        }

        if (_selected is not null)
        {
            _selected = null;
            RefreshPlayerUi();
            return;
        }

        if (_plan is { IsEmpty: false })
        {
            Game.Instance.Audio.PlayUi(UiSound.Cancel);
            _plan.RemoveLast();
            RefreshPlan();
        }
    }

    private Combatant? OccupantInView(HexCoord cell) => View.Combatants.FirstOrDefault(c => c.IsActive && c.Position == cell && Knows(c));

    /// <summary>La file a changé : fantôme, cases atteignables, barre d'actions et aperçus.</summary>
    private void RefreshPlan()
    {
        if (_plan is null)
        {
            return;
        }

        _reachable = CellsToWalk(_plan);
        if (_selected is not null && !_plan.Projected.CanPlay(_plan.Ghost, _selected))
        {
            _selected = null;
        }

        UpdateGhost();
        UpdateFoeGhosts();
        var slots = new List<CombatHud.PlanSlot>();
        int points = _hero.DecisionPoints;
        foreach (PlannedAction action in _plan.Actions)
        {
            points -= action.Cost;
            slots.Add(action switch
            {
                PlannedMove move => new CombatHud.PlanSlot($"MARCHE · {move.Path.Count}", null, 0, points, true),
                PlannedCard card => new CombatHud.PlanSlot(card.Card.Definition.Name.ToUpperInvariant(), ArtOf(card.Card.Definition), card.Cost, points, false, card.Combo is { } combo && ComboKnown(combo) ? combo.Name.ToUpperInvariant() : null),
                PlannedTopple topple => new CombatHud.PlanSlot(_session.IsTree(topple.Rock) ? "ARBRE" : "ROCHER", null, action.Cost, points, true),
                PlannedSwap => new CombatHud.PlanSlot(Shown.HeldName.ToUpperInvariant(), null, action.Cost, points, true),
                _ => new CombatHud.PlanSlot("FUITE", null, action.Cost, points, true),
            });
        }

        _hud.SetPlan(slots, _plan.Ghost.DecisionPoints, visible: true);
        SendPlan(_plan, ready: false);
        FindClash();
        RefreshPlayerUi();
    }

    /// <summary>Le fantôme du héros se tient là où le héros finira ses déplacements.</summary>
    private void UpdateGhost()
    {
        if (_ghost is null)
        {
            return;
        }

        bool show = _plan is not null && _plan.Ghost.Position != _hero.Position;
        _ghost.Visible = show;
        if (!show)
        {
            return;
        }

        _ghost.SnapTo(_grid.CellToWorld(_plan!.Ghost.Position));
        // Il regarde la cible de sa dernière carte, sinon l'ennemi le plus proche.
        Combatant? focus = _plan.Actions.OfType<PlannedCard>().LastOrDefault(a => a.Target is not null)?.Target
            ?? KnownFoes(_session, _hero).OrderBy(e => e.Position.DistanceTo(_plan.Ghost.Position)).FirstOrDefault();
        if (focus is not null)
        {
            _ghost.FaceTowards(_grid.CellToWorld(focus.Position));
        }
    }

    /// <summary>
    /// Qui cette carte pousserait, et jusqu'où, depuis l'état de fin de file. <c>null</c> si elle ne peut pas viser cette cible.
    /// </summary>
    private IReadOnlyList<CombatantPushedEvent>? PushesOf(CardInstance card, Combatant projectedTarget)
    {
        if (_plan is null)
        {
            return null;
        }

        CombatSession trial = _plan.Projected.CreatePreview();
        int actor = IndexIn(_plan.Projected, _plan.Ghost);
        int target = IndexIn(_plan.Projected, projectedTarget);
        var pushes = new List<CombatantPushedEvent>();
        using IDisposable watch = trial.Events.Subscribe<CombatantPushedEvent>(pushes.Add);
        if (!trial.TryPlayCard(trial.Combatants[actor], card, trial.Combatants[target]))
        {
            return null;
        }

        return pushes;
    }

    private static int IndexIn(CombatSession session, Combatant combatant)
    {
        for (int i = 0; i < session.Combatants.Count; i++)
        {
            if (session.Combatants[i] == combatant)
            {
                return i;
            }
        }

        return -1;
    }

    private int PathOf(CardDefinition definition) => _cardData.TryGetValue(definition, out CardResource? data) ? data.Path : 0;

    private Texture2D? ArtOf(CardDefinition definition) => _cardData.TryGetValue(definition, out CardResource? data) ? data.Illustration : null;

    // ───────────────────────────── Interface ─────────────────────────────

    private void RefreshPlayerUi()
    {
        if (_plan is null)
        {
            return;
        }

        Combatant ghost = _plan.Ghost;
        CombatSession view = _plan.Projected;
        RefreshHeroPanel();
        RefreshHand(interactive: true);
        RefreshEnemies();
        RefreshPreviewLabels();
        RefreshOrders();
        _hud.SetActions(canEndTurn: true, FleeOffer(), SwapOffer());

        var hints = new List<(HexCoord, Color)>(FireHints(view));
        hints.AddRange(FloodHints(view));
        hints.AddRange(OtherHints());
        // Les chemins déjà prévus restent tracés, plus vifs que les cases atteignables.
        foreach (PlannedMove move in _plan.Actions.OfType<PlannedMove>())
        {
            hints.AddRange(move.Path.Select(c => (c, PlannedPathColor)));
        }

        string hint;
        if (_pointing)
        {
            hints.AddRange(KnownFoes(view, ghost).Select(e => (e.Position, TargetColor)));
            hint = "Désigne l'ennemi que tes alliés doivent abattre.   (clic droit : annuler)";
        }
        else if (_selected is { } card)
        {
            CardDefinition definition = card.Definition;
            foreach (HexCoord cell in view.Arena.Coords)
            {
                int distance = cell.DistanceTo(ghost.Position);
                if (distance >= definition.MinRange && distance <= view.EffectiveMaxRange(definition, ghost.Position, cell))
                {
                    hints.Add((cell, RangeColor));
                }
            }

            List<Combatant> targets = TargetsOf(card).ToList();
            hints.AddRange(targets.Select(t => (t.Position, TargetColor)));
            hint = definition.Targeting == CardTargeting.Self ? $"{definition.Name} : sur toi.   ({ConfirmHint} : jouer)"
                : targets.Count > 0 && InputActions.OnPad ? $"{definition.Name}   ({ConfirmHint} : jouer sur la cible)"
                : targets.Count > 0
                ? $"{definition.Name} : clique sur une cible en rouge.   (clic droit : annuler)"
                : $"{definition.Name} : aucune cible à portée.";

            if (_hovered is { } aimed && OccupantInView(aimed) is { } target && targets.Contains(target) && PushesOf(card, target) is { } pushes)
            {
                // Ce que vaut le coup, et rien de plus : le compte de ce qu'il restera à l'autre, c'est au joueur de le faire.
                // Quelqu'un prendra le coup à sa place : c'est lui qu'on montre, avant de frapper et non après.
                Combatant? cover = definition.Kind == CardKind.Attack ? view.GuardOf(target, ghost) : null;
                hint = view.DamageRange(ghost, cover ?? target, definition) is { High: > 0 } blow
                    ? $"{definition.Name} sur {target.Name} : {RangeText(blow)} dégâts"
                    : $"{definition.Name} sur {target.Name}";
                if (cover is not null)
                {
                    hints.Add((cover.Position, GoldColor));
                    hint += $"   ·   {cover.Name} prendra le coup à sa place";
                }

                foreach (CombatantPushedEvent push in pushes)
                {
                    hints.AddRange(push.Path.Select(c => (c, PushColor)));
                    hint += $"   ·   {DescribePush(push)}";
                }

                if (definition.Effects.OfType<CurrentEffect>().Any())
                {
                    IReadOnlyList<Combatant> shocked = view.Conducted(ghost, target);
                    hints.AddRange(shocked.Select(c => (c.Position, CurrentColor)));
                    string names = string.Join(", ", shocked.Where(c => c != target).Select(c => c.Name));
                    hint += shocked.Count == 0 ? string.Empty : names.Length == 0 ? "   ·   le courant la traverse" : $"   ·   le courant touche aussi {names}";
                }
            }
        }
        else
        {
            hints.AddRange(_reachable.Keys.Where(c => c != ghost.Position).Select(c => (c, view.TradeSpots.ContainsKey(c) || view.Litter.ContainsKey(c) ? FindColor : ReachColor)));
            hint = _plan.TurnEnds
                ? $"{InputActions.KeyOf(InputActions.EndTurn)} : jouer ton tour.   Clic droit : retirer la dernière action."
                : _plan.IsEmpty
                    ? $"Une case bleue pour bouger, une carte pour agir, {InputActions.KeyOf(InputActions.EndTurn)} pour valider."
                    : $"Encore une action, ou {InputActions.KeyOf(InputActions.EndTurn)} pour valider.";

            if (_hovered is { } cell && cell != ghost.Position)
            {
                Combatant? occupant = OccupantInView(cell);
                if (RoomHint(view, cell) is { } peculiar)
                {
                    hint = peculiar;
                }
                else if ((view.IsRock(cell) || view.IsTree(cell)) && RockHint(view, ghost, cell, hints) is { } rock)
                {
                    hint = rock;
                }
                else if (occupant is not null)
                {
                    hint = $"{occupant.Name}   ·   niv. {occupant.Level}   ·   PV {occupant.Hp} / {occupant.MaxHp}";
                }
                else if (_reachable.TryGetValue(cell, out int steps) && WalkWhen(cell) is var when && (when == WalkTiming.AfterCards ? view.PathTo(ghost, cell) : _session.PathTo(_hero, cell)) is { } path)
                {
                    hints.AddRange(path.Select(c => (c, PathColor)));
                    string exit = view.ExitCells.Contains(cell) ? "   ·   SORTIE : tu pourras fuir d'ici" : string.Empty;
                    int burn = view.FireOnTheWay(ghost, cell);
                    string fire = burn > 0 ? $"   ·   LE FEU : −{burn} PV" : string.Empty;
                    string tide = view.NextFlood().Contains(cell) ? "   ·   L'EAU VA MONTER ICI" : view.NextEmbers().Contains(cell) ? "   ·   DES BRAISES VONT TOMBER ICI" : string.Empty;
                    string high = view.HeightDifference(cell, ghost.Position) > 0 ? "   ·   EN HAUTEUR : portée et dégâts en plus" : string.Empty;
                    string order = when switch
                    {
                        WalkTiming.Now => "Aller ici tout de suite",
                        WalkTiming.AfterCards => "Jouer d'abord les cartes prévues, puis aller ici",
                        _ when _plan.Flees => "Tu fuis d'ici : renonce à la fuite pour bouger",
                        _ => "Trop loin pour les cartes prévues : retire-les, ou valide d'abord",
                    };
                    string find = string.Concat(path.Where(view.Litter.ContainsKey).Select(c => $"   ·   TU RAMASSES : {view.Litter[c].Definition.Name}"));
                    hint = $"{order} : {steps} pas{find}{high}{fire}{tide}{exit}";
                }
                else if (view.Litter.TryGetValue(cell, out CardInstance? lying))
                {
                    hint = $"{lying.Definition.Name}   ·   Passe sur la case pour la ramasser.";
                }
                else if (view.TradeSpots.TryGetValue(cell, out TradeSpot? spot))
                {
                    hint = view.IsTree(spot.Anchor) ? "L'œil du bûcheron : d'ici, tu peux abattre l'arbre doré." : "L'œil du mineur : d'ici, le rocher doré roule plus loin et frappe plus fort.";
                }
                else if (view.ExitCells.Contains(cell))
                {
                    hint = "SORTIE : mets-toi dessus pour fuir.";
                }
            }
        }

        if (_plan.Flees)
        {
            hint = $"Tu fuiras au début de ton prochain tour, si aucun coup ne te touche.   ({InputActions.KeyOf(InputActions.EndTurn)} : valider)";
            hints.Add((ghost.Position, ExitCallColor));
        }

        if (_session.CaptainOrder is { Target: { IsActive: true } called })
        {
            hints.Add((_plan.Project(called).Position, GoldColor with { A = 0.4f }));
        }

        _hud.SetHint(_otherText + HintOr(hint) + _clash);
        _grid.SetHintOverlay(hints);
        _grid.SetHighlight(_hovered);
    }

    private static string RangeText((int Low, int High) blow) => blow.Low == blow.High ? $"{blow.Low}" : $"{blow.Low}–{blow.High}";

    /// <summary>Étiquettes au-dessus des têtes : pour les siens, ce que la file va changer. Pour les autres, rien de promis.</summary>
    private void RefreshPreviewLabels()
    {
        if (_plan is null)
        {
            return;
        }

        foreach (Combatant combatant in _session.Combatants.Where(c => c.IsActive))
        {
            Combatant after = _plan.Project(combatant);
            if (combatant.Team != _hero.Team || (after.Hp == combatant.Hp && after.Block == combatant.Block))
            {
                SetUnitLabel(combatant, combatant.Hp);
                continue;
            }

            string outcome = after.IsAlive ? $"{after.Hp}/{combatant.MaxHp}" : "VAINCU";
            string block = after.Block > 0 ? $"   ◆{after.Block}" : string.Empty;
            _views[combatant].SetLabel($"{combatant.Name}   {combatant.Hp} → {outcome}{block}", GoldColor, throughWalls: true);
        }
    }

    private void RefreshHeroPanel()
    {
        Combatant shown = _awaitingPlayer ? Shown : _hero;
        CombatSession view = _awaitingPlayer ? View : _session;
        var extras = new List<string>();
        float morale = view.MoraleOf(shown);
        if (Mathf.Abs(morale) > 0.001f)
        {
            extras.Add($"MORAL {morale * 100f:+0;-0} %");
        }

        if (shown.Block > 0)
        {
            extras.Add($"PARADE {shown.Block}");
        }

        if (shown.MoveCostMultiplier > 1)
        {
            extras.Add($"DÉPLACEMENT ×{shown.MoveCostMultiplier}");
        }

        if (shown.AttackCostBonus > 0)
        {
            extras.Add($"ATTAQUES +{shown.AttackCostBonus} PD");
        }

        if (shown.Mana is { } mana)
        {
            extras.Insert(0, $"MANA {mana}");
        }

        _hud.UpdateMana(shown.Mana ?? 0);
        _hud.UpdateHero(_hero.Name, _hero.Level, _hero.Hp, _hero.MaxHp, shown.DecisionPoints, Math.Max(_heroTurnDecisionPoints, _hero.DecisionPoints), string.Join("   ·   ", extras), view.MaxSteps(shown));
    }

    private void RefreshHand(bool interactive)
    {
        // Pendant la composition, les cartes déjà dans la file ont quitté la main du fantôme.
        Combatant shown = interactive ? Shown : _hero;
        CombatSession view = interactive ? View : _session;
        IEnumerable<CombatHud.HandCard> cards = shown.Cards.Playable.Select(card =>
        {
            CardDefinition definition = card.Definition;
            string details = definition.Targeting == CardTargeting.Self
                ? string.Empty
                : definition.MinRange == definition.MaxRange
                    ? $"  ·  portée {definition.MaxRange}"
                    : $"  ·  portée {definition.MinRange}-{definition.MaxRange}";
            return new CombatHud.HandCard(card, view.CardCost(shown, card), interactive && view.CanPlay(shown, card), card == _selected, details, ArtOf(definition), CardXp(definition), HandText(definition), PathOf(definition));
        });
        _hud.SetHand(cards, interactive);
    }

    private bool _furyAnnounced;

    /// <summary>Texte de la carte en main, avec l'apport de l'arme : le bâton se lit sur chaque sort.</summary>
    private string? HandText(CardDefinition definition)
        => _cardData.TryGetValue(definition, out CardResource? data) && !definition.IsDead
            ? data.Describe(definition.Level, _session.Fury + Shown.Power + (definition.IsMagic ? Shown.SpellPower : Shown.ArmsPower(definition)) + (definition.Kind == CardKind.Attack ? _session.PerkDamage(Shown) : 0), Shown.Mastered) + CardResource.Engraving(definition.Trait) + EdgeText(definition)
            : null;

    /// <summary>Ce que le hasard et la surprise ajoutent à une attaque.</summary>
    private string EdgeText(CardDefinition definition)
    {
        if (definition.Kind != CardKind.Attack)
        {
            return string.Empty;
        }

        int chance = CombatSession.CritChance(Shown, definition);
        return (chance > 0 ? $"\nCritique {chance} %" : string.Empty) + (_session.StrikesFromShadow(_hero) ? $"\nSurprise +{_session.Rules.SneakDamage * 100:0} %" : string.Empty);
    }

    private void RefreshEnemies()
    {
        int hidden = _session.EnemiesOf(_hero).Count(e => !Knows(e));
        IEnumerable<CombatHud.EnemyRow> unseen = hidden == 0 ? Array.Empty<CombatHud.EnemyRow>() : new[] { new CombatHud.EnemyRow(null, $"Dans le noir : {hidden}", "ON NE SAIT PAS", null, IntentOtherColor) };
        _hud.SetEnemies(KnownFoes(_session, _hero).Select(e =>
        {
            Portraits.TryGetValue(e, out Texture2D? portrait);
            (string intent, Texture2D? art, Color color) = DescribeIntent(e);
            return new CombatHud.EnemyRow(portrait, $"{e.Name}  niv. {e.Level}   PV {e.Hp}/{e.MaxHp}", intent, art, color) { Id = e.Id };
        }).Concat(unseen));
    }

    /// <summary>Barre d'initiative : l'ordre de jeu à partir de <paramref name="current"/>, sur un tour de table.</summary>
    private void RefreshInitiative(Combatant? current)
    {
        IReadOnlyList<Combatant> all = _session.Combatants;
        int start = current is null ? 0 : Math.Max(0, IndexIn(_session, current));
        var entries = new List<CombatHud.InitiativeEntry>();
        for (int i = 0; i < all.Count; i++)
        {
            Combatant combatant = all[(start + i) % all.Count];
            if (!combatant.IsActive)
            {
                continue;
            }

            if (!Knows(combatant))
            {
                entries.Add(new CombatHud.InitiativeEntry(null, "?", false, combatant == current, 1, 1));
                continue;
            }

            Portraits.TryGetValue(combatant, out Texture2D? portrait);
            if (combatant == _hero)
            {
                portrait ??= HeroPortrait;
            }

            entries.Add(new CombatHud.InitiativeEntry(portrait, combatant.Name, combatant.Team == Team.Players, combatant == current, combatant.Hp, combatant.MaxHp));
        }

        _hud.SetInitiative(entries);
    }


    /// <summary>
    /// Texte de l'intention d'un ennemi (voir <see cref="MonsterBrain.Intent"/>) : la carte annoncée
    /// et ses dégâts estimés, moral compris. Couleur : rouge pour une attaque, violet pour un
    /// statut, bleu pour le reste.
    /// </summary>
    private (string Text, Texture2D? Art, Color Color) DescribeIntent(Combatant enemy)
    {
        if (enemy.IsFleeing)
        {
            return ("FUIT LE COMBAT", null, IntentOtherColor);
        }

        MonsterIntent intent = MonsterBrain.Intent(_session, enemy);
        Texture2D? art = intent.Card is { } card && _cardData.TryGetValue(card, out CardResource? data) ? data.Illustration : null;
        string name = intent.Card?.Name.ToUpperInvariant() ?? string.Empty;
        // Un tourbillon n'a pas de cible désignée : on annonce ce que risque le héros.
        Combatant target = intent.Target ?? _hero;
        (int Low, int High) damage = intent.Card is { } announced ? _session.DamageRange(enemy, target, announced) : (0, 0);
        // Une bande contre une autre, un allié : dire à qui le coup est destiné quand ce n'est pas au héros.
        string aim = target.Id != _hero.Id && target.Team != enemy.Team ? $" → {target.Name}" : string.Empty;
        string damageText = (damage.High > 0 ? $" · {RangeText(damage)} DÉGÂTS" : string.Empty) + aim;

        return intent.Kind switch
        {
            MonsterIntentKind.Attack => ($"VA FRAPPER : {name}{damageText}", art, IntentAttackColor),
            MonsterIntentKind.Debuff => ($"VA IMPOSER : {name}", art, IntentStatusColor),
            MonsterIntentKind.Prepared => ($"COUP PRÉPARÉ : {name}{damageText}", art, IntentAttackColor),
            MonsterIntentKind.Skill => ($"VA JOUER : {name}", art, IntentOtherColor),
            MonsterIntentKind.Dodge => ("VA ESQUIVER TON COUP PRÉPARÉ", null, IntentOtherColor),
            MonsterIntentKind.GreatBlow => ($"GRAND COUP : {_session.Master!.Name.ToUpperInvariant()} · {_session.PreviewDamage(enemy, _hero, _session.Master.Damage)} DÉGÂTS", null, IntentAttackColor),
            MonsterIntentKind.Chant => ($"RITUEL {_session.RitualStep} / {_session.Goal!.Rounds}  ·  BLESSE-LE", null, IntentStatusColor),
            MonsterIntentKind.Flee => (_session.IsMakingOff(enemy) ? "FILE AVEC LA BOURSE" : "CHERCHE À FUIR", null, IntentOtherColor),
            _ => ("S'APPROCHE", null, IntentOtherColor),
        };
    }

    private void RefreshLabels()
    {
        foreach ((Combatant combatant, UnitView view) in _views)
        {
            if (combatant.IsActive)
            {
                SetUnitLabel(combatant, combatant.Hp);
            }
        }

        RefreshHeroPanel();
        RefreshEnemies();
        RefreshInitiative(_session.Current);
    }

    /// <summary>Outil de développement : le héros a déjà préparé son coup.</summary>
    public void ShowReady()
    {
        _session.RaiseBrace(_hero, 8, _hero.Cards.Hand[0].Definition, 1, lasts: true);
        SetUnitLabel(_hero, _hero.Hp);
    }

    private void SetUnitLabel(Combatant combatant, int hp)
    {
        string block = combatant.Block > 0 ? $"   ◆{combatant.Block}" : string.Empty;
        // Un gros à côté prendra le premier coup à sa place : le savoir avant de frapper.
        block += combatant.Team != Team.Players && hp > 0 && _session.GuardOf(combatant, _hero) is not null ? "   " + GameTranslation.Say("COUVERT") : string.Empty;
        // Le coup préparé attend : tant qu'il est là, on le voit.
        block += combatant.Brace is { Lasts: true } ? "   " + GameTranslation.Say("COUP PRÊT") : string.Empty;
        block += _session.CaptainOrder?.Target == combatant ? "   " + GameTranslation.Say("CIBLE DU GROUPE") : string.Empty;
        Color color = _session.Goal?.Who == combatant.Id && _session.GoalState == FightGoalState.Open ? GoldColor : combatant.Team == Team.Players ? new Color(0.812f, 0.937f, 1f) : combatant.Team == Team.Rivals ? RivalsColor : new Color(1f, 0.75f, 0.75f);
        _views[combatant].SetLabel($"{combatant.Name}   {hp}/{combatant.MaxHp}{block}", color, throughWalls: true);
    }

    /// <summary>Assombrit l'extérieur de la zone de combat et marque les cases de fuite.</summary>
    private void DrawZone()
    {
        var zone = new List<(HexCoord, Color)>();
        foreach (HexCoord cell in _grid.Map.Coords)
        {
            // Hors du terrain, rien n'est marqué : le décor se fond dans la nuit (HexGridView.DarkenBeyond).
            if (!_session.Arena.Contains(cell))
            {
                continue;
            }

            if (_finds.ContainsKey(cell) || _session.TradeSpots.ContainsKey(cell))
            {
                zone.Add((cell, FindColor));
            }
            else if (_session.TradeSpots.Any(s => s.Value.Anchor == cell))
            {
                zone.Add((cell, AnchorColor));
            }
            else if (_session.ExitCells.Contains(cell))
            {
                zone.Add((cell, ExitColor));
            }
        }

        _grid.SetZoneOverlay(zone);
    }

    private void ShowOutcome()
    {
        string names = string.Join(", ", _session.Combatants.Where(c => c.Team != Team.Players && !c.IsAlive).Select(c => c.Name));
        Log.Info(LogCategory, $"Fin du combat : {_session.Outcome}");
        (string header, string text) = _session.Outcome switch
        {
            CombatOutcome.Victory => ("VICTOIRE", names.Length > 0 ? $"Vaincu : {names}." : "Les ennemis ont pris la fuite."),
            CombatOutcome.Fled => ("FUITE RÉUSSIE", "Tu as échappé au combat.\nL'ennemi garde ses blessures… et ta trace."),
            _ => ("DÉFAITE", "Tu t'effondres."),
        };

        if (!_hero.IsAlive && _session.Outcome != CombatOutcome.Defeat)
        {
            text += $"\n{Link?.Other?.Name ?? "Un ami"} te relève.";
        }

        string details = OutcomeDetails?.Invoke(_session) ?? string.Empty;

        Game.Instance.Audio.PlayUi(_session.Outcome == CombatOutcome.Defeat ? UiSound.Defeat : UiSound.Victory);
        if (_session.Outcome == CombatOutcome.Defeat && HeroFell is not null)
        {
            // L'écran de mort recouvre le terrain, puis on quitte le combat derrière lui.
            _hud.SetHand(Array.Empty<CombatHud.HandCard>(), interactive: false);
            HeroFell(_killer?.Name ?? string.Empty);
            GetTree().CreateTimer(1.4, processAlways: true, processInPhysics: false, ignoreTimeScale: true).Timeout += Close;
            return;
        }

        // La main se défausse : l'avis de fin occupe l'écran.
        _hud.SetHand(Array.Empty<CombatHud.HandCard>(), interactive: false);
        _hud.ShowSummary(header, text, OutcomeSigns?.Invoke() ?? Array.Empty<CombatHud.FightSign>(), details, CardGains?.Invoke() ?? Array.Empty<CombatHud.CardGain>(), LeavesLoot?.Invoke() == true ? "VOIR LE BUTIN" : "CONTINUER", Close);
        if (_autoplay)
        {
            GetTree().CreateTimer(2.0).Timeout += () =>
            {
                _hud.HideNotice();
                Close();
            };
        }
    }

    private void Close()
    {
        Engine.TimeScale = _baseTimeScale;
        _rig?.EndCloseUp();
        foreach (Combatant bearer in _session.Combatants.Where(c => c.Team == _hero.Team))
        {
            _views[bearer].CarriesLantern = false;
        }

        foreach (IDisposable subscription in _subscriptions)
        {
            subscription.Dispose();
        }

        _subscriptions.Clear();
        _hud.CardPressed -= OnCardPressed;
        _hud.CardDragStarted -= OnCardDragStarted;
        _hud.CardDropped -= OnCardDropped;
        _hud.EndTurnPressed -= OnEndTurnPressed;
        _hud.FleePressed -= OnFleePressed;
        _hud.SwapPressed -= OnSwapPressed;
        _hud.OrderPressed -= OnOrderPressed;
        ForgetTerrain();
        _hud.PlanSlotPressed -= OnPlanSlotPressed;
        _hud.PlanSlotMoved -= OnPlanSlotMoved;
        _hud.LowerHand(false);
        _ghost?.QueueFree();
        _ghost = null;
        _otherGhost?.QueueFree();
        _otherGhost = null;
        _runningPlan = null;
        ClearFinds();
        _grid.SetZoneOverlay(Array.Empty<(HexCoord, Color)>());
        _grid.SetHintOverlay(Array.Empty<(HexCoord, Color)>());
        // Les étiquettes PV au-dessus des têtes ne servent qu'en combat.
        foreach (UnitView view in _views.Values)
        {
            view.SetLabel(string.Empty);
        }

        StandDown();
        _hud.ShowExploration();
        Finished?.Invoke(_session);
        QueueFree();
    }

    // ───────────────────────────── Animation des événements ─────────────────────────────

    private void SubscribeToEvents()
    {
        void On<T>(Func<T, Task> animate) => _subscriptions.Add(_session.Events.Subscribe<T>(e => _pending.Enqueue(() => animate(e))));

        SubscribeToTerrain(_subscriptions.Add);
        SubscribeToRooms(_subscriptions.Add);
        SubscribeToFinds(_subscriptions.Add);
        SubscribeToGoals(_subscriptions.Add);

        On<TurnStartedEvent>(e =>
        {
            _hud.SetBanner($"TOUR {e.Round}   ·   {(Knows(e.Combatant) ? e.Combatant.Name.ToUpperInvariant() : "DANS LE NOIR")}{(_session.Fury > 0 ? $"   ·   ACHARNEMENT +{_session.Fury}" : string.Empty)}");
            if (_session.Fury > 0 && !_furyAnnounced)
            {
                _furyAnnounced = true;
                _hud.Flash("ACHARNEMENT", "Le combat s'éternise : à chaque tour, tous les coups font plus mal.", 2.2);
            }

            Relax(e.Combatant);
            RefreshGoal();
            RefreshInitiative(e.Combatant);
            return Task.CompletedTask;
        });

        On<CombatantMovedEvent>(e => _views[e.Combatant].MoveAlong(e.Path.Select(_grid.CellToWorld).ToList(), WalkSpeed));

        On<CardPlayedEvent>(e =>
        {
            Log.Info(LogCategory, $"{e.Source.Name} joue {e.Card.Name}{(e.Target is null ? string.Empty : $" sur {e.Target.Name}")}");
            UnitView view = _views[e.Source];
            if (e.Target is not null)
            {
                view.FaceTowards(_views[e.Target].GlobalPosition);
            }

            Sfx? used = e.Card.ItemId is { } item ? SoundOfItem?.Invoke(item) : null;
            _itemSounded = used is not null;
            if (used is { } sound)
            {
                Game.Instance.Audio.Play(sound);
            }

            _strike = StrikeOf(e.Card);
            view.Wield(_strike);

            // L'attaque a déjà été jouée pendant la fenêtre de parade : le coup tombe tout de suite.
            if (_skipAttackAnimationOf == e.Source)
            {
                _skipAttackAnimationOf = null;
                return Task.CompletedTask;
            }

            view.ShowFloatingText(e.Card.Name.ToUpperInvariant(), e.Card.Kind == CardKind.Status ? StatusColor : InfoColor);
            if (e.Card.Kind == CardKind.Attack)
            {
                PlayStrike(e.Card, view);
            }

            // Une parade ne frappe personne : il se met en garde, le geste viendra avec le coup d'en face.
            if (OnlyGuards(e.Card) && AnimationOf(e.Card, delayed: false).StartsWith("Melee_Block", StringComparison.Ordinal))
            {
                RaiseGuard(e.Source);
                return Wait(0.2);
            }

            return e.Card.Kind == CardKind.Attack && e.Target is { } target && !Adjacent(view, _views[target])
                ? Shoot(e.Card, view, _views[target])
                : view.PlayAction(StrikeAnimation(e.Source, e.Card), 0.5f);
        });

        // Un coup de trop : il fend l'air là où l'autre n'est plus.
        On<CardWastedEvent>(e =>
        {
            UnitView view = _views[e.Source];
            _strike = StrikeOf(e.Card);
            view.Wield(_strike);
            view.ShowFloatingText("DANS LE VIDE", InfoColor);
            PlayStrike(e.Card, view, -4f);
            return view.PlayAction(StrikeAnimation(e.Source, e.Card), 0.6f);
        });

        On<AllyOrderGivenEvent>(e =>
        {
            if (e.Leader.Ai is null || e.Order is null)
            {
                return Task.CompletedTask;
            }

            SayOrder(e.Leader, e.Order.Kind, e.Order.Target ?? e.Order.Leader);
            return Wait(0.7);
        });

        _subscriptions.Add(_session.Events.Subscribe<DamageDealtEvent>(e =>
        {
            // Copies : l'état aura changé quand l'animation jouera.
            int hpAfter = e.Target.Hp;
            bool guardGone = e.Target.Block == 0;
            if (e.Target == _hero)
            {
                _killer = e.Source;
            }

            bool heavy = _nextHitHeavy || e.Critical || hpAfter <= 0;
            bool finisher = hpAfter <= 0 && EndsFight(e.Target);
            _nextHitHeavy = false;
            _pending.Enqueue(async () =>
            {
                UnitView view = _views[e.Target];
                if (e.Damage > 0)
                {
                    ImpactProfile impact = ImpactFeel.Of(e.Damage, e.Target.MaxHp, heavy, Feel);
                    view.PlayImpact(_views[e.Source].GlobalPosition, impact.Severity);
                    if (Game.Instance.Settings.CombatSparks)
                    {
                        view.Shatter(_views[e.Source].GlobalPosition, _strike, e.Critical ? 1f : impact.Severity, lit: true);
                    }

                    string number = e.Damage.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    view.PopNumber(e.Critical ? $"{number} !" : number, e.Critical ? GoldColor : HitColor, impact.TextScale * (e.Critical ? 1.35f : 1f));
                    if (e.Critical)
                    {
                        // Or pour le héros et les siens, braise quand c'est lui qui prend.
                        Color flare = e.Target.Team == Team.Players ? HitColor : GoldColor;
                        view.ShowFloatingText("COUP CRITIQUE", flare);
                        view.CritBurst(_views[e.Source].GlobalPosition, flare);
                        _rig?.Punch(0.75f + (0.25f * impact.Severity));
                        _rig?.AddTrauma(0.22f * Feel.ShakeScale);
                    }

                    Game.Instance.Audio.PlayImpact(_strike, view.Visual.Body, impact.Severity, heavy, e.Critical, view.Visual.SoundPitch);
                    if (hpAfter > 0)
                    {
                        Game.Instance.Audio.PlayVoice(view.Visual.Voice, VoiceCue.Hurt, -3f + (4f * impact.Severity), view.Visual.SoundPitch);
                    }

                    if (e.Target == _hero && hpAfter > 0)
                    {
                        // Le héros accuse le coup : sa voix, et l'écran qui vire au rouge un instant.
                        Game.Instance.Audio.Play(Sfx.Hurt, -3f + 5f * impact.Severity);
                        _hud.Wound(0.35f + 0.65f * impact.Severity);
                    }

                    _rig?.AddTrauma(impact.Trauma);
                    Hitstop(impact.Hitstop + (e.Critical ? CritHold : 0));
                    if (finisher)
                    {
                        StartFinisher(_views[e.Source].GlobalPosition, view.GlobalPosition);
                    }
                }

                if (e.Blocked > 0)
                {
                    view.PopNumber($"-{e.Blocked} PARADE", BlockColor, 0.8f);
                    if (Game.Instance.Settings.CombatSparks)
                    {
                        view.Clang(_views[e.Source].GlobalPosition, lit: true);
                    }

                    view.Flash(new Color(BlockColor, 0.6f), 0.2);
                    Game.Instance.Audio.Play(Sfx.Block, e.Damage > 0 ? -5f : 0f);
                    if (guardGone)
                    {
                        Relax(e.Target);
                    }

                    if (e.Damage == 0)
                    {
                        view.FaceTowards(_views[e.Source].GlobalPosition);
                        _ = view.PlayAction(CaughtBlow, 0.3f);
                        _rig?.AddTrauma(0.12f * Feel.ShakeScale);
                        Hitstop(Feel.MinHitstop);
                    }
                }

                SetUnitLabel(e.Target, hpAfter);
                await Wait(0.28);
            });
        }));

        // Enchaînement parfait : le coup offert frappe comme un coup lourd (secousse, arrêt sur image).
        _subscriptions.Add(_session.Events.Subscribe<ComboResolvedEvent>(e => _nextHitHeavy |= e.Outcome == ComboOutcome.Perfect));

        On<DefenseResolvedEvent>(e =>
        {
            UnitView defender = _views[e.Defender];
            switch (e.Outcome)
            {
                case DefenseOutcome.Perfect:
                    defender.Flash(new Color(GoldColor, 0.75f), 0.3);
                    defender.ShowFloatingText("RIPOSTE", GoldColor);
                    defender.FaceTowards(_views[e.Attacker].GlobalPosition);
                    Game.Instance.Audio.Play(Sfx.Block, 4f, 1.25f);
                    _rig?.AddTrauma(0.2f * Feel.ShakeScale);
                    Hitstop(Feel.MaxHitstop);
                    break;
                case DefenseOutcome.Parried:
                    defender.Flash(new Color(BlockColor, 0.6f), 0.2);
                    if (e.Prevented > 0)
                    {
                        defender.PopNumber($"-{e.Prevented} PARÉ", BlockColor, 0.8f);
                    }

                    Game.Instance.Audio.Play(Sfx.Block);
                    break;
                case DefenseOutcome.DodgeFailed:
                    defender.ShowFloatingText("EN PLEIN MOUVEMENT", DamageColor);
                    break;
            }

            return Task.CompletedTask;
        });

        // Il n'est plus là quand le coup tombe : un bond de côté, et la lame passe.
        On<DodgedEvent>(async e =>
        {
            UnitView defender = _views[e.Defender];
            defender.Puff();
            defender.ShowFloatingText("ESQUIVÉ", Inks.Awakening);
            Game.Instance.Audio.PlaySwing(_strike, -4f, 1.2f);
            await defender.Shove(new[] { _grid.CellToWorld(e.Cell) });
            defender.FaceTowards(_views[e.Attacker].GlobalPosition);
        });

        On<BlockGainedEvent>(e =>
        {
            _views[e.Combatant].ShowFloatingText($"+{e.Amount} PARADE", BlockColor);
            return Wait(0.3);
        });

        On<HealedEvent>(e =>
        {
            UnitView view = _views[e.Combatant];
            view.PopNumber($"+{e.Amount} PV", HealColor);
            view.Flash(new Color(HealColor, 0.55f), 0.35);
            if (!_itemSounded)
            {
                Game.Instance.Audio.Play(Sfx.Drink);
            }

            _itemSounded = false;
            return Wait(0.45);
        });

        On<StatusCuredEvent>(e =>
        {
            _views[e.Combatant].ShowFloatingText(e.Count > 0 ? $"− {e.Count} STATUT{(e.Count > 1 ? "S" : string.Empty)}" : "AUCUN STATUT", HealColor);
            _views[e.Combatant].Flash(new Color(HealColor, 0.45f), 0.3);
            return Wait(0.4);
        });

        On<WeaponSwappedEvent>(e =>
        {
            UnitView view = _views[e.Combatant];
            ShowWeapon?.Invoke(view, e.Combatant);
            view.ShowFloatingText(e.Combatant.HeldName.ToUpperInvariant(), GoldColor);
            view.Flash(new Color(GoldColor, 0.4f), 0.25);
            Game.Instance.Audio.Play(Sfx.Equip);
            return Wait(0.35);
        });

        On<WeaponSharpenedEvent>(e =>
        {
            _views[e.Combatant].ShowFloatingText($"LAME AIGUISÉE  +{e.Edge}", StatusColor);
            Game.Instance.Audio.Play(Sfx.Craft);
            return Wait(0.4);
        });

        On<StrikePreparedEvent>(e =>
        {
            _views[e.Source].ShowFloatingText("PRÉPARE UN COUP", StatusColor);
            RaiseWeapon(e.Source, e.Card);
            _views[e.Target].ShowFloatingText("VISÉ", StatusColor);
            return Wait(0.5);
        });

        On<RiposteEvent>(e =>
        {
            UnitView view = _views[e.Source];
            view.FaceTowards(_views[e.Target].GlobalPosition);
            view.ShowFloatingText("RIPOSTE", BlockColor);
            return view.PlayAction("Melee_1H_Attack_Stab", 0.3f);
        });

        On<BraceRaisedEvent>(e =>
        {
            _views[e.Source].ShowFloatingText(e.Source.Brace is { Lasts: true } ? "PRÊT À FRAPPER" : "LANCE EN ARRÊT", BlockColor);
            SetUnitLabel(e.Source, e.Source.Hp);
            RaiseWeapon(e.Source, e.Card);
            return Wait(0.3);
        });

        // Il a marché sur la pointe : le porteur ne fait que tenir bon, d'où un geste bref et un choc lourd.
        On<BraceStruckEvent>(e =>
        {
            UnitView view = _views[e.Source];
            Relax(e.Source, strikeGone: true);
            view.FaceTowards(_views[e.Target].GlobalPosition);
            _views[e.Target].ShowFloatingText(e.Card.Effects.Any(x => x is LyingInWaitEffect) ? "CUEILLI" : "ARRÊTÉ NET", StatusColor);
            SetUnitLabel(e.Source, e.Source.Hp);
            _nextHitHeavy = true;
            _strike = StrikeOf(e.Card);
            view.Wield(_strike);
            PlayStrike(e.Card, view, 2f, 0.9f);
            return view.PlayAction(AnimationOf(e.Card, delayed: true), 0.35f);
        });

        On<PreparedStrikeResolvedEvent>(e =>
        {
            UnitView view = _views[e.Source];
            Relax(e.Source, strikeGone: true);
            if (!e.Hit)
            {
                view.ShowFloatingText("COUP PRÉPARÉ RATÉ", InfoColor);
                return Wait(0.6);
            }

            _nextHitHeavy = true;
            _strike = StrikeOf(e.Card);
            view.Wield(_strike);
            PlayStrike(e.Card, view, 3f, 0.85f);
            view.FaceTowards(_views[e.Target].GlobalPosition);
            return view.PlayAction(AnimationOf(e.Card, delayed: true), 0.5f);
        });

        On<StatusCardAddedEvent>(e =>
        {
            _views[e.Target].ShowFloatingText($"+ {e.Card.Name.ToUpperInvariant()}", StatusColor);
            if (e.Target == _hero)
            {
                string where = e.Destination == PileDestination.Hand ? "dans ta main" : "dans ta défausse";
                Game.Instance.Audio.PlayUi(UiSound.Notice);
                _hud.Flash("STATUT IMPOSÉ", $"{e.Card.Name} ajoutée {where}.\n{e.Card.Description}", 2.2);
            }

            return Wait(0.5);
        });

        On<StatusDamageEvent>(e =>
        {
            UnitView poisoned = _views[e.Combatant];
            poisoned.PopNumber(e.Damage.ToString(System.Globalization.CultureInfo.InvariantCulture), PoisonColor, 0.9f);
            poisoned.ShowFloatingText(e.Card.Name.ToUpperInvariant(), PoisonColor);
            poisoned.Flash(new Color(PoisonColor, 0.5f), 0.25);
            return Wait(0.3);
        });

        On<CombatantDiedEvent>(async e =>
        {
            Log.Info(LogCategory, $"{e.Combatant.Name} tombe.");
            UnitView fallen = _views[e.Combatant];
            Game.Instance.Audio.Play(Sfx.Fall, 0f, fallen.Visual.SoundPitch);
            Game.Instance.Audio.PlayVoice(fallen.Visual.Voice, VoiceCue.Death, 2f, fallen.Visual.SoundPitch);
            if (e.Combatant == _hero)
            {
                Game.Instance.Audio.Play(Sfx.Death);
                // Si l'autre héros tient encore, on continue de le regarder.
                Game.Instance.Audio.Muffled = _session.Outcome == CombatOutcome.Defeat;
            }

            fallen.Burst(Vector3.Up, new Color(0.62f, 0.58f, 0.52f), 18, 2.2f);
            _rig?.AddTrauma(0.25f * Feel.ShakeScale);
            await fallen.Die();
            if (e.Combatant.Team != _hero.Team)
            {
                await ShowNextFoe();
            }
        });

        On<FleeAttemptedEvent>(e =>
        {
            _views[e.Combatant].ShowFloatingText("TENTE DE FUIR", GoldColor);
            return Wait(0.5);
        });

        On<FleeFailedEvent>(e =>
        {
            _views[e.Combatant].ShowFloatingText("FUITE ÉCHOUÉE", DamageColor);
            return Wait(0.5);
        });

        On<CombatantFledEvent>(e => _views[e.Combatant].FadeOut());

        // Moral dynamique (§7.9) : seules les vraies secousses s'affichent (chef abattu, allié
        // tombé, PV bas) ; le petit regain d'un camp qui abat un ennemi reste discret.
        On<MoraleChangedEvent>(e =>
        {
            if (e.Change > -0.09f || !e.Combatant.IsActive)
            {
                return Task.CompletedTask;
            }

            bool broken = _session.MoraleBroken(e.Combatant);
            _views[e.Combatant].ShowFloatingText(broken ? "MORAL BRISÉ" : "MORAL EN BAISSE", broken ? DamageColor : StatusColor);
            Log.Info(LogCategory, $"Moral de {e.Combatant.Name} : {e.Morale:+0.00;-0.00}.");
            return Wait(0.4);
        });
    }

    private string AnimationOf(CardDefinition card, bool delayed)
        => _cardData.TryGetValue(card, out CardResource? data)
            ? (delayed ? data.DelayedAnimationName : data.AnimationName)
            : string.Empty;


    // ───────────────────────────── Parade en temps réel (§7.11) ─────────────────────────────

    /// <summary>
    /// L'attaque peut-elle être parée ? Un coup direct d'un ennemi sur le héros joué par un humain, et qui s'est mis en garde.
    /// Les charges (le déplacement s'anime avant le coup) et les coups préparés (résolus en début
    /// de tour, déjà annoncés et contrés par la parade des cartes) ne le sont pas.
    /// </summary>
    private bool IsParryable(Combatant attacker, CombatDecision decision, Combatant defender)
        => decision.Kind == CombatDecisionKind.PlayCard
            && decision.Target == defender
            && defender.OnGuard
            && _session.GuardOf(defender, attacker) is null
            && attacker.Team != defender.Team
            && decision.Card is { } card
            && card.Definition.Effects.Any(e => e is DamageEffect or AreaDamageEffect)
            && !card.Definition.Effects.OfType<ChargeEffect>().Any();

    /// <summary>
    /// Joue l'annonce de l'attaque et la fenêtre de parade : l'anneau se resserre sur le héros
    /// pendant que le monstre frappe ; l'impact de l'animation tombe quand l'anneau touche le cercle.
    /// </summary>
    /// <returns>Le résultat, à donner à la simulation avant qu'elle n'applique le coup.</returns>
    private async Task<DefenseOutcome> RunDefense(Combatant attacker, CardDefinition card)
    {
        // Les événements en attente (déplacement du monstre…) se jouent d'abord.
        await PlayPendingEvents();
        RefreshLabels();

        UnitView view = _views[attacker];
        // Qui frappe sort de l'ombre.
        view.Visible = true;
        view.FaceTowards(_views[_hero].GlobalPosition);

        // Option d'accessibilité : parade réussie d'office, jamais parfaite.
        if (Game.Instance.Settings.AutoReactions)
        {
            Lesson?.Judge(parried: true);
            return DefenseOutcome.Parried;
        }

        view.Flash(new Color(DamageColor, 0.75f), 0.5);
        view.ShowFloatingText("!", DamageColor);

        DefenseOutcome outcome = DefenseOutcome.Missed;
        DefenseTuning timing = Defense.Eased(ReactionEase.Parry(attacker.Level - _hero.Level, card.Cost) * HeldExpertise().Ease)
            with { LeadTime = ReactionEase.Lead(Defense.LeadTime, card.Cost, GD.Randf()) };
        timing = Taught(timing);
        _parrying = true;
        var herald = new ReactionRing.Herald($"{attacker.Name} · {card.Name}", DamageColor, _camera.UnprojectPosition(view.GlobalPosition + (Vector3.Up * 1.1f)));
        await RunReactionRing(view, AnimationOf(card, delayed: false), StrikeOf(card), _views[_hero], attacker, timing, "Pare", herald, offset =>
        {
            outcome = _dodgePressed && offset is { } at ? DefenseTiming.GradeDodge(at, timing) : DefenseTiming.Grade(offset, timing);
            Log.Info(LogCategory, $"{(_dodgePressed ? "Esquive" : "Parade")} contre {attacker.Name} : {outcome} (écart {FormatOffset(offset)}, t={Time.GetTicksMsec()} ms).");
            ShowDefenseVerdict(_hud.Reaction, outcome, offset);
            Lesson?.Judge(outcome != DefenseOutcome.Missed);
        }, canDodge: Lesson is null && _session.DodgeCell(attacker, _hero, card) is not null);
        return outcome;
    }

    /// <summary>
    /// Fenêtre de réaction commune à la parade et aux enchaînements (§7.11) : l'anneau se resserre
    /// sur <paramref name="ringOn"/> pendant que <paramref name="striker"/> frappe, et l'impact de
    /// l'animation tombe quand l'anneau touche le cercle. Un seul appui compte.
    /// </summary>
    /// <param name="striker">Celui qui frappe.</param>
    /// <param name="animation">Son animation (l'impact est supposé à la moitié).</param>
    /// <param name="strike">Bruit du coup.</param>
    /// <param name="ringOn">Celui qui reçoit le coup : l'anneau le suit à l'écran.</param>
    /// <param name="skipCardAnimationOf">Combattant dont la carte qui suit ne doit pas rejouer l'animation (déjà jouée ici).</param>
    /// <param name="timing">Fenêtres de ce geste, selon sa difficulté.</param>
    /// <param name="action">Ce qu'on fait en appuyant (« Pare », « Enchaîne »).</param>
    /// <param name="herald">L'annonce, avant que l'anneau ne bouge.</param>
    /// <param name="verdict">Appelé dès l'appui, ou dès que la fenêtre est passée, avec l'écart à l'impact (<c>null</c> : pas d'appui).</param>
    /// <param name="canDodge">La seconde touche, l'esquive, est proposée.</param>
    /// <returns>Quand le coup tombe, pour que les dégâts suivent l'animation.</returns>
    private async Task RunReactionRing(UnitView striker, string animation, StrikeSound strike, UnitView ringOn, Combatant? skipCardAnimationOf, DefenseTuning timing, string action, ReactionRing.Herald? herald, Action<double?> verdict, bool canDodge = false)
    {
        double impactInAnimation = striker.ActionLength(animation) * 0.5;
        double lead = Math.Max(timing.LeadTime, impactInAnimation);
        _ringLead = lead;
        (double? demoOffset, bool demo) = DemoReaction(timing);

        ReactionRing ring = _hud.Reaction;
        ring.Habits = Habits;
        ring.Position = RingPlace(ringOn);
        ring.Begin(action, lead, timing.ParryWindow, timing.PerfectWindow, canDodge ? timing.DodgeWindow : 0, herald: herald);
        _defensePress = null;
        _canDodge = canDodge;
        _dodgePressed = false;
        // Avant zéro, c'est l'annonce : l'anneau attend, grand ouvert, et la touche ne répond pas encore.
        _defenseElapsed = -timing.HeraldTime;
        Game.Instance.Audio.PlayUi(UiSound.Notice);
        Game.Instance.Audio.Play(Sfx.Gong, -7f, 1.9f);
        _defenseFrameTicks = Time.GetTicksUsec();
        _defenseActive = true;
        UpdateTimeScale();
        bool attackStarted = false;
        bool judged = false;

        try
        {
            while (true)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                _defenseElapsed = Math.Min(_defenseElapsed + GetProcessDeltaTime(), herald is null || !OS.GetCmdlineUserArgs().Contains("--hold-press") ? RingHold : double.MaxValue);
                _defenseFrameTicks = Time.GetTicksUsec();

                if (!attackStarted && _defenseElapsed >= lead - impactInAnimation)
                {
                    attackStarted = true;
                    _skipAttackAnimationOf = skipCardAnimationOf;
                    Game.Instance.Audio.PlaySwing(strike, 0f, striker.Visual.SoundPitch);
                    Game.Instance.Audio.PlayVoice(striker.Visual.Voice, VoiceCue.Attack, 0f, striker.Visual.SoundPitch);
                    _ = striker.PlayAction(animation, 1f);
                }

                if (demo && _defensePress is null && demoOffset is { } offset && _defenseElapsed >= lead + offset)
                {
                    _defensePress = _defenseElapsed;
                    _dodgePressed = canDodge && OS.GetCmdlineUserArgs().Any(a => a is "--react=dodge" or "--react=slip");
                }

                ring.Position = RingPlace(ringOn);
                ring.Elapsed = _defenseElapsed;

                if (!judged && (_defensePress is not null || DefenseTiming.IsClosed(_defenseElapsed - lead, timing)))
                {
                    judged = true;
                    verdict(_defensePress - lead);
                }

                // On attend l'impact pour rendre la main : les dégâts tombent avec le coup.
                if (judged && _defenseElapsed >= lead)
                {
                    return;
                }
            }
        }
        finally
        {
            _defenseActive = false;
            _parrying = false;
            _canDodge = false;
            if (!attackStarted)
            {
                _skipAttackAnimationOf = null;
            }
        }
    }

    /// <summary>Au-dessus de sa tête, pour qu'on le voie parer ; jamais sur la file des tours, en haut de l'écran.</summary>
    private Vector2 RingPlace(UnitView on)
    {
        Vector2 head = _camera.UnprojectPosition(on.GlobalPosition + (Vector3.Up * 2f));
        return new Vector2(head.X, Mathf.Max(head.Y - 72f, 225f));
    }

    /// <summary>Option de développement « --hold-ring=-0.2 » : l'anneau s'arrête à cet instant, le temps d'une capture.</summary>
    private static readonly double RingHold = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--hold-ring=", StringComparison.Ordinal)) is { } hold
        ? hold["--hold-ring=".Length..].ToFloat() : double.MaxValue;

    /// <summary>Ce que le héros sait faire de ce qu'il tient en ce moment (donné par le monde).</summary>
    public Func<Combatant, Isekai.Simulation.Progression.WeaponExpertise> ExpertiseOf { get; set; } = _ => default;

    /// <summary>Les gestes que le joueur connaît déjà (donnés par le monde).</summary>
    public Isekai.Simulation.Feel.ActionHabits Habits { get; set; } = new();

    private Isekai.Simulation.Progression.WeaponExpertise HeldExpertise() => ExpertiseOf(_hero);

    private static string FormatOffset(double? offset)
        => offset?.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) ?? "aucun appui";

    // ───────────────────────────── Enchaînements offensifs (§7.11) ─────────────────────────────

    /// <summary>
    /// Joue la prochaine action de la file validée. Si elle termine un enchaînement, son QTE suit
    /// aussitôt ; à la fin de la file, le tour passe.
    /// </summary>
    private async Task PlayNextPlannedAction(TurnPlanner running)
    {
        if (running.ExecuteNext())
        {
            if (_hero.PendingCombo is { } pending)
            {
                await PlayPendingEvents();
                RefreshLabels();
                _session.ResolveCombo(_hero, await RunCombo(pending));
            }

            return;
        }

        Log.Info(LogCategory, $"{(_walkAfter is null ? "Tour validé" : "Cartes jouées avant de marcher")} : {running.Played}/{running.Actions.Count} action(s) jouée(s).");
        running.Finish(endTurn: _walkAfter is null);
        _runningPlan = null;
        if (_walkAfter is { } cell)
        {
            _walkAfter = null;
            _session.TryMove(_hero, cell);
        }
    }

    /// <summary>
    /// QTE d'un enchaînement : l'anneau se resserre sur la cible pendant que le héros frappe le
    /// coup offert. Réussi : le coup porte ; parfait : plus fort ; raté : seul le bonus est perdu.
    /// </summary>
    private async Task<ComboOutcome> RunCombo(PendingCombo pending)
    {
        ComboDefinition combo = pending.Combo;
        UnitView heroView = _views[_hero];
        heroView.FaceTowards(_views[pending.Target].GlobalPosition);
        string animation = ComboData.TryGetValue(combo, out ComboResource? data) ? data.AnimationName : string.Empty;

        // Un enchaînement caché pas encore découvert reste un mystère jusqu'au verdict.
        // Le coup appuyé (§7.11 bis) revient à chaque tour : pas d'annonce, rien que l'anneau, et un anneau plus vif.
        bool press = combo.IsPress;
        if (press && combo.Blow is { } blow && _cardData.TryGetValue(blow, out CardResource? pressed))
        {
            animation = pressed.AnimationName;
        }

        string announce = ComboKnown(combo) || press ? combo.Name.ToUpperInvariant() : "ENCHAÎNEMENT ?";
        if (!press)
        {
            heroView.ShowFloatingText(announce, GoldColor);
            heroView.Flash(new Color(GoldColor, 0.5f), 0.25);
        }

        if (Game.Instance.Settings.AutoReactions)
        {
            _ = heroView.PlayAction(animation, 1f);
            await Wait(0.3);
            return ComboOutcome.Hit;
        }

        ComboOutcome outcome = ComboOutcome.Missed;
        DefenseTuning timing = Defense.Eased(ReactionEase.Combo(combo.Sequence.Count) * HeldExpertise().Ease)
            with { LeadTime = ReactionEase.Lead(Defense.LeadTime, 3, GD.Randf()) };
        if (press)
        {
            timing = timing with { LeadTime = timing.LeadTime * 0.75, HeraldTime = 0 };
        }

        ReactionRing.Herald? herald = press ? null : new ReactionRing.Herald(announce, GoldColor, null);
        timing = Taught(timing);
        await RunReactionRing(heroView, animation, _strike, _views[pending.Target], null, timing, press ? "Appuie" : "Enchaîne", herald, offset =>
        {
            outcome = ComboTiming.Grade(offset, timing);
            Log.Info(LogCategory, $"{(press ? "Coup appuyé" : "Enchaînement")} {combo.Name} : {outcome} (écart {FormatOffset(offset)}, t={Time.GetTicksMsec()} ms).");
            switch (outcome)
            {
                case ComboOutcome.Perfect:
                    _hud.Reaction.ShowResult("Parfait !", GoldColor, sparks: 2);
                    break;
                case ComboOutcome.Hit:
                    _hud.Reaction.ShowResult(press ? "Appuyé !" : "Enchaîné !", GoldColor, sparks: 1);
                    break;
                default:
                    _hud.Reaction.ShowResult(offset is null ? "Raté" : offset < 0 ? "Trop tôt" : "Trop tard", InfoColor);
                    break;
            }
        });

        if (!press && outcome != ComboOutcome.Missed && DiscoverCombo(combo))
        {
            Game.Instance.Audio.PlayUi(UiSound.Notice);
            _hud.Flash("ENCHAÎNEMENT DÉCOUVERT", $"{combo.Name}\n{combo.Description}", 2.4);
        }

        return outcome;
    }

    private static void ShowDefenseVerdict(ReactionRing ring, DefenseOutcome outcome, double? offset)
    {
        switch (outcome)
        {
            case DefenseOutcome.Perfect:
                ring.ShowResult("Parade parfaite !", GoldColor, sparks: 2);
                break;
            case DefenseOutcome.Parried:
                ring.ShowResult("Paré", BlockColor, sparks: 1);
                break;
            case DefenseOutcome.Dodged:
                ring.ShowResult("Esquivé !", Inks.Awakening, sparks: 2);
                break;
            case DefenseOutcome.DodgeFailed:
                ring.ShowResult(offset < 0 ? "Parti trop tôt" : "Parti trop tard", DamageColor);
                break;
            default:
                ring.ShowResult(offset is null ? "Raté" : offset < 0 ? "Trop tôt" : "Trop tard", InfoColor);
                break;
        }
    }

    /// <summary>
    /// Option de développement « --react=perfect|parry|dodge|slip|miss » : appuie seul, pile à l'impact,
    /// un peu après, ou jamais ; dodge et slip esquivent, juste ou trop tard (captures et vérification sans clavier).
    /// </summary>
    private static (double? Offset, bool Active) DemoReaction(DefenseTuning timing)
    {
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            switch (arg)
            {
                case "--react=perfect":
                    return (0.0, true);
                case "--react=parry":
                    return ((timing.PerfectWindow + timing.ParryWindow) / 2, true);
                case "--react=dodge":
                    return (0.0, true);
                case "--react=slip":
                    return (timing.DodgeWindow + 0.02, true);
                case "--react=miss":
                    return (null, true);
            }
        }

        return (null, false);
    }

    // ───────────────────────────── Ressenti : temps et vitesse (§4.1) ─────────────────────────────

    /// <summary>Un critique tient l'image un peu plus longtemps.</summary>
    private const double CritHold = 0.07;

    /// <summary>Fige presque le jeu un court instant (temps réel), pour donner du poids à l'impact.</summary>
    private void Hitstop(double seconds)
    {
        if (seconds <= 0)
        {
            return;
        }

        _hitstopUntil = Math.Max(_hitstopUntil, Time.GetTicksUsec() + (ulong)(seconds * 1_000_000));
        UpdateTimeScale();
    }

    /// <summary>
    /// Vitesse du jeu : normale quand le joueur a la main (le sablier compte en vraies secondes),
    /// accélérée pendant les animations (réglage « Ressenti », plus le combat rapide), presque
    /// figée pendant un arrêt sur image. Tout part de la vitesse de lancement (option de test).
    /// </summary>
    private void UpdateTimeScale()
    {
        double scale = _baseTimeScale;
        if (Rushing && FinisherScale() is null)
        {
            scale *= AnimationSpeed * RushSpeed;
        }
        else if (Time.GetTicksUsec() < _hitstopUntil)
        {
            scale *= HitstopTimeScale;
        }
        else if (FinisherScale() is { } slow)
        {
            scale *= slow;
        }
        else if (!_awaitingPlayer && !_preparing && !_defenseActive)
        {
            scale *= AnimationSpeed * (Game.Instance.Settings.FastCombat ? FastSpeed : 1);
        }

        Engine.TimeScale = scale;
    }

    /// <summary>Combien le jeu accélère tant que la touche est tenue, et au bout de combien de temps elle compte comme tenue.</summary>
    private const double RushSpeed = 4.5;
    private const ulong RushHoldMs = 220;

    private ulong? _rushSince;

    /// <summary>
    /// Touche « combat rapide » gardée appuyée : on regarde passer ce que font les autres. Jamais quand le joueur a la main,
    /// ni pendant une parade : le bon moment doit rester jouable.
    /// </summary>
    internal bool Rushing => _rushSince is { } since && Time.GetTicksMsec() - since >= RushHoldMs && Input.IsActionPressed(InputActions.CombatSpeed) && !_awaitingPlayer && !_preparing && !_defenseActive;

    private void ToggleFastCombat()
    {
        bool fast = !Game.Instance.Settings.FastCombat;
        Game.Instance.Settings.SetFastCombat(fast);
        Game.Instance.Audio.PlayUi(UiSound.Click);
        _hud.Flash(fast ? "COMBAT RAPIDE" : "VITESSE NORMALE", fast ? $"{InputActions.KeyOf(InputActions.CombatSpeed)} pour revenir, ou garde-la appuyée pour aller encore plus vite." : $"{InputActions.KeyOf(InputActions.CombatSpeed)} pour accélérer, ou garde-la appuyée.", 1.2);
    }

    private async Task Wait(double seconds) => await ToSignal(GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);
}
