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
using Isekai.Simulation.Feel;
using Isekai.Simulation.Hex;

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
    private static readonly Color StatusColor = new(0.70f, 0.58f, 1f);
    private static readonly Color InfoColor = new(0.863f, 0.902f, 0.949f);
    private static readonly Color GoldColor = new(1f, 0.784f, 0.341f);
    private static readonly Color OutsideColor = new(0.01f, 0.015f, 0.03f, 0.62f);
    private static readonly Color ExitColor = new(1f, 0.302f, 0.369f, 0.3f);
    private static readonly Color ReachColor = new(0.247f, 0.663f, 1f, 0.12f);
    private static readonly Color PathColor = new(0.498f, 0.816f, 1f, 0.5f);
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
    private HexGridView _grid = null!;
    private Camera3D _camera = null!;
    private CombatHud _hud = null!;
    private Combatant _hero = null!;
    private IReadOnlyDictionary<Combatant, UnitView> _views = null!;
    private IReadOnlyDictionary<CardDefinition, CardResource> _cardData = null!;

    private bool _pumping;
    private bool _awaitingPlayer;
    private CardInstance? _selected;
    private HexCoord? _hovered;
    private Dictionary<HexCoord, int> _reachable = new();
    private Combatant? _turnOwner;
    private int _actionsThisTurn;
    private int _heroTurnDecisionPoints;
    private int _lastHeroRound = -1;
    private TurnClock _clock = null!;
    private int _clockRound = -1;
    private bool _preparing;
    private double _preparationLeft;
    private IReadOnlyList<HexCoord> _startChoices = Array.Empty<HexCoord>();

    // Option de développement « --autoplay » : le héros est joué par l'IA des monstres, pour
    // vérifier un combat complet automatiquement (captures, recherche de blocages).
    private readonly bool _autoplay = System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--autoplay") >= 0;

    // Ressenti (§4.1).
    private TacticalCamera? _rig;
    private double _baseTimeScale = 1;
    private ulong _hitstopUntil;
    private bool _nextHitHeavy;

    /// <summary>Réglages du ressenti des coups (arrêt sur image, secousse), à donner avant <see cref="Begin"/>.</summary>
    public ImpactTuning Feel { get; set; } = new();

    /// <summary>Remplissage de la jauge d'XP d'une carte (0 à 1), ou <c>null</c> pour une carte sans XP (statut).</summary>
    public Func<CardDefinition, float?> CardXp { get; set; } = _ => null;

    /// <summary>XP gagnée par les cartes, à animer dans l'avis de fin (lu après <see cref="OutcomeDetails"/>).</summary>
    public Func<IReadOnlyList<CombatHud.CardGain>>? CardGains { get; set; }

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
        _hero = session.Combatants.First(c => c.Ai is null);
        _rig = camera.GetParentOrNull<TacticalCamera>();
        _baseTimeScale = Engine.TimeScale;

        SubscribeToEvents();
        _hud.CardPressed += OnCardPressed;
        _hud.CardDragStarted += OnCardDragStarted;
        _hud.CardDropped += OnCardDropped;
        _hud.EndTurnPressed += OnEndTurnPressed;
        _hud.FleePressed += OnFleePressed;
        _hud.ShowCombat();
        DrawZone();

        Log.Info(LogCategory, $"Début du combat : {string.Join(", ", session.Combatants)}");
        FaceEnemies();
        RefreshLabels();
        Game.Instance.Audio.PlayUi(UiSound.Notice);

        // Le mode automatique (tests) saute la préparation, comme un choix sans alternative.
        if (_autoplay || heroStartChoices.Count <= 1 || System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--no-prep") >= 0)
        {
            StartBattle();
        }
        else
        {
            EnterPreparation(heroStartChoices);
        }
    }

    private void FaceEnemies()
    {
        foreach (Combatant combatant in _session.Combatants)
        {
            Combatant nearestEnemy = _session.EnemiesOf(combatant).OrderBy(e => e.Position.DistanceTo(combatant.Position)).First();
            _views[combatant].FaceTowards(_grid.CellToWorld(nearestEnemy.Position));
        }
    }

    private void StartBattle()
    {
        _session.Start();
        _hud.Flash("COMBAT", "Un ennemi te barre la route.");
        Pump();
    }

    // ───────────────────────────── Préparation ─────────────────────────────

    private void EnterPreparation(IReadOnlyList<HexCoord> choices)
    {
        _preparing = true;
        _startChoices = choices;
        _preparationLeft = _session.Rules.PreparationSeconds;
        _hud.SetEndTurnText("PRÊT");
        _hud.SetActions(canEndTurn: true, canFlee: false);
        _hud.SetHand(Array.Empty<CombatHud.HandCard>(), interactive: false);
        _hud.Flash("PRÉPARATION", "Choisis ta case de départ.");
        RefreshEnemies();
        RefreshPreparationUi();
    }

    private void RefreshPreparationUi()
    {
        var hints = _startChoices.Select(c => (c, c == _hero.Position ? PathColor : StartChoiceColor)).ToList();
        _grid.SetHintOverlay(hints);
        _grid.SetHighlight(_hovered);
        _hud.SetHint("Préparation : clique sur une case bleue pour choisir ton départ.   ·   ESPACE ou PRÊT : commencer.");
        _hud.SetTimer("PRÉPARATION", _preparationLeft);
    }

    private void OnPreparationClick(HexCoord cell)
    {
        if (cell == _hero.Position)
        {
            return;
        }

        if (_startChoices.Contains(cell) && _session.TryPlaceBeforeStart(_hero, cell))
        {
            Game.Instance.Audio.PlayUi(UiSound.Select);
            _views[_hero].SnapTo(_grid.CellToWorld(cell));
            FaceEnemies();
            RefreshPreparationUi();
        }
        else
        {
            Game.Instance.Audio.PlayUi(UiSound.Error);
        }
    }

    private void FinishPreparation()
    {
        if (!_preparing)
        {
            return;
        }

        _preparing = false;
        _hud.SetEndTurnText("FIN DU TOUR");
        _hud.SetTimer(null);
        Log.Info(LogCategory, $"Préparation terminée : départ en {_hero.Position}.");
        StartBattle();
    }

    // ───────────────────────────── Temps ─────────────────────────────

    /// <summary>Fait couler la préparation ou le sablier du tour ; à zéro, on passe à la suite.</summary>
    private void TickTime(double delta)
    {
        if (_preparing)
        {
            _preparationLeft -= delta;
            _hud.SetTimer("PRÉPARATION", Math.Max(0, _preparationLeft));
            if (_preparationLeft <= 0)
            {
                FinishPreparation();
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
        if (_preparing)
        {
            HexCoord? cell = _grid.PickCell(_camera, GetViewport().GetMousePosition());
            if (cell != _hovered)
            {
                _hovered = cell;
                _grid.SetHighlight(_hovered);
            }
        }

        TickTime(delta);
        if (!_awaitingPlayer)
        {
            return;
        }

        // Survol recalculé à chaque image : la caméra peut bouger sans que la souris bouge.
        HexCoord? hovered = _grid.PickCell(_camera, GetViewport().GetMousePosition());
        if (hovered != _hovered)
        {
            _hovered = hovered;
            RefreshPlayerUi();
        }
    }

    public override void _UnhandledInput(InputEvent inputEvent)
    {
        if (inputEvent.IsActionPressed(InputActions.CombatSpeed))
        {
            ToggleFastCombat();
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
        else if (inputEvent.IsActionPressed(InputActions.Cancel))
        {
            CancelSelection();
            GetViewport().SetInputAsHandled();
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
        _grid.SetHintOverlay(Array.Empty<(HexCoord, Color)>());
        _grid.SetHighlight(null);
        _hud.SetActions(false, false);
        RefreshHand(interactive: false);

        try
        {
            while (true)
            {
                await PlayPendingEvents();
                RefreshLabels();

                if (_session.IsOver)
                {
                    _clock.EndTurn();
                    _hud.SetTimer(null);
                    ShowOutcome();
                    return;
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

                if (current == _hero && !_autoplay && _clockRound != _session.Round)
                {
                    _clockRound = _session.Round;
                    _clock.EndTurn();
                    _clock.StartTurn();
                }

                if (current.Ai is null && !_autoplay)
                {
                    EnterPlayerInput();
                    return;
                }

                await Wait(MonsterActionDelay);
                CombatDecision decision = MonsterBrain.Decide(_session, current);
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

    private async Task PlayPendingEvents()
    {
        while (_pending.Count > 0)
        {
            await _pending.Dequeue()();
        }
    }

    private void EnterPlayerInput()
    {
        if (_session.Round != _lastHeroRound)
        {
            _lastHeroRound = _session.Round;
            _heroTurnDecisionPoints = _hero.DecisionPoints;
        }

        _awaitingPlayer = true;
        _reachable = _session.ReachableCells(_hero);
        _hovered = _grid.PickCell(_camera, GetViewport().GetMousePosition());
        if (_selected is not null && !_session.CanPlay(_hero, _selected))
        {
            _selected = null;
        }

        RefreshPlayerUi();
    }

    // ───────────────────────────── Actions du joueur ─────────────────────────────

    private void OnCardPressed(CardInstance card)
    {
        if (!_awaitingPlayer)
        {
            return;
        }

        if (card.Definition.Targeting == CardTargeting.Self)
        {
            if (_session.TryPlayCard(_hero, card, null))
            {
                _selected = null;
                Pump();
            }

            return;
        }

        _selected = _selected == card ? null : card;
        RefreshPlayerUi();
    }

    /// <summary>Glisser une carte la sélectionne (sauf une carte sur soi, jouée au lâcher).</summary>
    private void OnCardDragStarted(CardInstance card)
    {
        if (_awaitingPlayer && card.Definition.Targeting != CardTargeting.Self && _selected != card)
        {
            _selected = card;
            RefreshPlayerUi();
        }
    }

    /// <summary>Carte lâchée sur le terrain : jouée sur la case visée (ou sur soi).</summary>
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
        if (_grid.PickCell(_camera, screenPosition) is { } cell)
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
        Combatant? occupant = _session.Combatants.FirstOrDefault(c => c.IsActive && c.Position == cell);

        if (_selected is { } card)
        {
            if (occupant is not null && _session.TryPlayCard(_hero, card, occupant))
            {
                _selected = null;
                Pump();
            }
            else
            {
                Game.Instance.Audio.PlayUi(UiSound.Cancel);
                CancelSelection();
            }

            return;
        }

        if (occupant is null && cell != _hero.Position && _reachable.ContainsKey(cell) && _session.TryMove(_hero, cell))
        {
            Pump();
        }
        else if (cell != _hero.Position)
        {
            Game.Instance.Audio.PlayUi(UiSound.Error);
        }
    }

    private void OnEndTurnPressed()
    {
        if (_preparing)
        {
            FinishPreparation();
            return;
        }

        if (_awaitingPlayer && _session.EndTurn(_hero))
        {
            _selected = null;
            Pump();
        }
    }

    private void OnFleePressed()
    {
        if (_awaitingPlayer && _session.TryFlee(_hero))
        {
            _selected = null;
            Pump();
        }
    }

    private void CancelSelection()
    {
        if (_selected is null)
        {
            return;
        }

        _selected = null;
        RefreshPlayerUi();
    }

    // ───────────────────────────── Interface ─────────────────────────────

    private void RefreshPlayerUi()
    {
        RefreshHeroPanel();
        RefreshHand(interactive: true);
        RefreshEnemies();
        _hud.SetActions(canEndTurn: true, canFlee: _session.ExitCells.Contains(_hero.Position));

        var hints = new List<(HexCoord, Color)>();
        string hint;

        if (_selected is { } card)
        {
            CardDefinition definition = card.Definition;
            foreach (HexCoord cell in _session.Arena.Coords)
            {
                int distance = cell.DistanceTo(_hero.Position);
                if (distance >= definition.MinRange && distance <= _session.EffectiveMaxRange(definition, _hero.Position, cell))
                {
                    hints.Add((cell, RangeColor));
                }
            }

            List<Combatant> targets = _session.ValidTargets(_hero, card).ToList();
            hints.AddRange(targets.Select(t => (t.Position, TargetColor)));
            hint = targets.Count > 0
                ? $"{definition.Name} : clique sur une cible en rouge.   (clic droit : annuler)"
                : $"{definition.Name} : aucune cible à portée.";
        }
        else
        {
            hints.AddRange(_reachable.Keys.Where(c => c != _hero.Position).Select(c => (c, ReachColor)));
            hint = "Choisis une carte, ou clique sur une case pour te déplacer.";

            if (_hovered is { } cell && cell != _hero.Position)
            {
                Combatant? occupant = _session.Combatants.FirstOrDefault(c => c.IsActive && c.Position == cell);
                if (occupant is not null)
                {
                    hint = $"{occupant.Name}   ·   niv. {occupant.Level}   ·   PV {occupant.Hp} / {occupant.MaxHp}";
                }
                else if (_reachable.TryGetValue(cell, out int steps) && _session.PathTo(_hero, cell) is { } path)
                {
                    hints.AddRange(path.Select(c => (c, PathColor)));
                    int cost = _session.MoveCost(_hero, steps);
                    string exit = _session.ExitCells.Contains(cell) ? "   ·   case de fuite" : string.Empty;
                    hint = $"Aller ici : {steps} case{(steps > 1 ? "s" : string.Empty)}   ·   {cost} PD{exit}";
                }
                else if (_session.ExitCells.Contains(cell))
                {
                    hint = "Case de fuite : depuis ici, tu peux tenter de fuir.";
                }
            }
        }

        _hud.SetHint(hint);
        _grid.SetHintOverlay(hints);
        _grid.SetHighlight(_hovered);
    }

    private void RefreshHeroPanel()
    {
        var extras = new List<string>();
        float morale = _session.MoraleOf(_hero);
        if (Mathf.Abs(morale) > 0.001f)
        {
            extras.Add($"MORAL {morale * 100f:+0;-0} %");
        }

        if (_hero.Block > 0)
        {
            extras.Add($"PARADE {_hero.Block}");
        }

        if (_hero.FreeSteps > 0)
        {
            extras.Add($"{_hero.FreeSteps} PAS PAYÉ");
        }

        if (_hero.MoveCostMultiplier > 1)
        {
            extras.Add($"DÉPLACEMENT ×{_hero.MoveCostMultiplier}");
        }

        if (_hero.AttackCostBonus > 0)
        {
            extras.Add($"ATTAQUES +{_hero.AttackCostBonus} PD");
        }

        _hud.UpdateHero(_hero.Name, _hero.Level, _hero.Hp, _hero.MaxHp, _hero.DecisionPoints, Math.Max(_heroTurnDecisionPoints, _hero.DecisionPoints), string.Join("   ·   ", extras));
    }

    private void RefreshHand(bool interactive)
    {
        IEnumerable<CombatHud.HandCard> cards = _hero.Cards.Hand.Select(card =>
        {
            CardDefinition definition = card.Definition;
            string details = definition.Targeting == CardTargeting.Self
                ? string.Empty
                : definition.MinRange == definition.MaxRange
                    ? $"  ·  portée {definition.MaxRange}"
                    : $"  ·  portée {definition.MinRange}-{definition.MaxRange}";
            Texture2D? art = _cardData.TryGetValue(definition, out CardResource? data) ? data.Illustration : null;
            return new CombatHud.HandCard(card, _session.CardCost(_hero, card), _session.CanPlay(_hero, card), card == _selected, details, art, CardXp(definition));
        });
        _hud.SetHand(cards, interactive);
    }

    private void RefreshEnemies()
    {
        _hud.SetEnemies(_session.EnemiesOf(_hero).Select(e =>
        {
            Portraits.TryGetValue(e, out Texture2D? portrait);
            (string intent, Texture2D? art, Color color) = DescribeIntent(e);
            return new CombatHud.EnemyRow(portrait, $"{e.Name}  niv. {e.Level}   PV {e.Hp}/{e.MaxHp}", intent, art, color);
        }));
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
        int damage = intent.Card?.Effects.OfType<DamageEffect>().Sum(d => d.Amount) ?? 0;
        string damageText = damage > 0 && intent.Target is { } target ? $" · {_session.PreviewDamage(enemy, target, damage)} DÉGÂTS" : string.Empty;

        return intent.Kind switch
        {
            MonsterIntentKind.Attack => ($"VA FRAPPER : {name}{damageText}", art, IntentAttackColor),
            MonsterIntentKind.Debuff => ($"VA IMPOSER : {name}", art, IntentStatusColor),
            MonsterIntentKind.Prepared => ($"COUP PRÉPARÉ : {name}{damageText}", art, IntentAttackColor),
            MonsterIntentKind.Skill => ($"VA JOUER : {name}", art, IntentOtherColor),
            MonsterIntentKind.Dodge => ("VA ESQUIVER TON COUP PRÉPARÉ", null, IntentOtherColor),
            MonsterIntentKind.Flee => ("CHERCHE À FUIR", null, IntentOtherColor),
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
    }

    private void SetUnitLabel(Combatant combatant, int hp)
    {
        string block = combatant.Block > 0 ? $"   ◆{combatant.Block}" : string.Empty;
        Color color = combatant.Team == Team.Players ? new Color(0.812f, 0.937f, 1f) : new Color(1f, 0.75f, 0.75f);
        _views[combatant].SetLabel($"{combatant.Name}   {hp}/{combatant.MaxHp}{block}", color);
    }

    /// <summary>Assombrit l'extérieur de la zone de combat et marque les cases de fuite.</summary>
    private void DrawZone()
    {
        var zone = new List<(HexCoord, Color)>();
        foreach (HexCoord cell in _grid.Map.Coords)
        {
            if (!_session.Arena.Contains(cell))
            {
                zone.Add((cell, OutsideColor));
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
        string names = string.Join(", ", _session.Combatants.Where(c => c.Team == Team.Monsters && !c.IsAlive).Select(c => c.Name));
        Log.Info(LogCategory, $"Fin du combat : {_session.Outcome}");
        (string header, string text) = _session.Outcome switch
        {
            CombatOutcome.Victory => ("VICTOIRE", names.Length > 0 ? $"Vaincu : {names}.\nChaque progrès se mérite." : "Les ennemis ont pris la fuite."),
            CombatOutcome.Fled => ("FUITE RÉUSSIE", "Tu as échappé au combat.\nL'ennemi garde ses blessures… et ta trace."),
            _ => ("DÉFAITE", "Tu t'effondres.\nTu reprends connaissance près du feu de camp."),
        };

        if (OutcomeDetails?.Invoke(_session) is { Length: > 0 } details)
        {
            text += "\n\n" + details;
        }

        Game.Instance.Audio.PlayUi(_session.Outcome == CombatOutcome.Defeat ? UiSound.Defeat : UiSound.Victory);
        // La main se défausse : l'avis de fin occupe l'écran.
        _hud.SetHand(Array.Empty<CombatHud.HandCard>(), interactive: false);
        _hud.ShowNotice(header, text, "CONTINUER", Close, CardGains?.Invoke());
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
        _grid.SetZoneOverlay(Array.Empty<(HexCoord, Color)>());
        _grid.SetHintOverlay(Array.Empty<(HexCoord, Color)>());
        // Les étiquettes PV au-dessus des têtes ne servent qu'en combat.
        foreach (UnitView view in _views.Values)
        {
            view.SetLabel(string.Empty);
        }

        _hud.ShowExploration();
        Finished?.Invoke(_session);
        QueueFree();
    }

    // ───────────────────────────── Animation des événements ─────────────────────────────

    private void SubscribeToEvents()
    {
        void On<T>(Func<T, Task> animate) => _subscriptions.Add(_session.Events.Subscribe<T>(e => _pending.Enqueue(() => animate(e))));

        On<TurnStartedEvent>(e =>
        {
            _hud.SetBanner($"TOUR {e.Round}   ·   {e.Combatant.Name.ToUpperInvariant()}");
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

            view.ShowFloatingText(e.Card.Name.ToUpperInvariant(), e.Card.Kind == CardKind.Status ? StatusColor : InfoColor);
            if (e.Card.Kind == CardKind.Attack)
            {
                Game.Instance.Audio.PlayCombat(CombatSound.Swing, -14f, view.Visual.SoundPitch);
            }

            return view.PlayAction(AnimationOf(e.Card, delayed: false), 0.5f);
        });

        _subscriptions.Add(_session.Events.Subscribe<DamageDealtEvent>(e =>
        {
            // Copies : l'état aura changé quand l'animation jouera.
            int hpAfter = e.Target.Hp;
            bool heavy = _nextHitHeavy || hpAfter <= 0;
            _nextHitHeavy = false;
            _pending.Enqueue(async () =>
            {
                UnitView view = _views[e.Target];
                if (e.Damage > 0)
                {
                    ImpactProfile impact = ImpactFeel.Of(e.Damage, e.Target.MaxHp, heavy, Feel);
                    view.PlayImpact(_views[e.Source].GlobalPosition, impact.Severity);
                    view.PopNumber(e.Damage.ToString(System.Globalization.CultureInfo.InvariantCulture), HitColor, impact.TextScale);
                    CombatSound sound = view.Visual.Squishy ? CombatSound.Squish : heavy ? CombatSound.HeavyHit : CombatSound.Hit;
                    Game.Instance.Audio.PlayCombat(sound, -9f + 7f * impact.Severity, view.Visual.SoundPitch);
                    _rig?.AddTrauma(impact.Trauma);
                    Hitstop(impact.Hitstop);
                }

                if (e.Blocked > 0)
                {
                    view.PopNumber($"-{e.Blocked} PARADE", BlockColor, 0.8f);
                    view.Flash(new Color(BlockColor, 0.6f), 0.2);
                    Game.Instance.Audio.PlayCombat(CombatSound.Block, e.Damage > 0 ? -12f : -6f);
                    if (e.Damage == 0)
                    {
                        _rig?.AddTrauma(0.12f * Feel.ShakeScale);
                        Hitstop(Feel.MinHitstop);
                    }
                }

                SetUnitLabel(e.Target, hpAfter);
                await Wait(0.28);
            });
        }));

        On<BlockGainedEvent>(e =>
        {
            _views[e.Combatant].ShowFloatingText($"+{e.Amount} PARADE", BlockColor);
            return Wait(0.3);
        });

        On<StrikePreparedEvent>(e =>
        {
            _views[e.Source].ShowFloatingText("PRÉPARE UN COUP", StatusColor);
            _views[e.Target].ShowFloatingText("VISÉ", StatusColor);
            return Wait(0.5);
        });

        On<PreparedStrikeResolvedEvent>(e =>
        {
            UnitView view = _views[e.Source];
            if (!e.Hit)
            {
                view.ShowFloatingText("COUP PRÉPARÉ RATÉ", InfoColor);
                return Wait(0.6);
            }

            _nextHitHeavy = true;
            Game.Instance.Audio.PlayCombat(CombatSound.Swing, -10f, view.Visual.SoundPitch * 0.85f);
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

        On<CombatantDiedEvent>(e =>
        {
            Log.Info(LogCategory, $"{e.Combatant.Name} tombe.");
            UnitView fallen = _views[e.Combatant];
            Game.Instance.Audio.PlayCombat(CombatSound.Fall, -6f, fallen.Visual.SoundPitch);
            fallen.Burst(Vector3.Up, new Color(0.62f, 0.58f, 0.52f), 18, 2.2f);
            _rig?.AddTrauma(0.25f * Feel.ShakeScale);
            return fallen.Die();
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


    // ───────────────────────────── Ressenti : temps et vitesse (§4.1) ─────────────────────────────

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
        if (Time.GetTicksUsec() < _hitstopUntil)
        {
            scale *= HitstopTimeScale;
        }
        else if (!_awaitingPlayer && !_preparing)
        {
            scale *= AnimationSpeed * (Game.Instance.Settings.FastCombat ? FastSpeed : 1);
        }

        Engine.TimeScale = scale;
    }

    private void ToggleFastCombat()
    {
        bool fast = !Game.Instance.Settings.FastCombat;
        Game.Instance.Settings.SetFastCombat(fast);
        Game.Instance.Audio.PlayUi(UiSound.Click);
        _hud.Flash(fast ? "COMBAT RAPIDE" : "VITESSE NORMALE", fast ? "Animations accélérées. V pour revenir." : "V pour accélérer.", 1.2);
    }

    private async Task Wait(double seconds) => await ToSignal(GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);
}
