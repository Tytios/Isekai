using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Progression;

namespace Isekai.Simulation.Combat;

/// <summary>
/// Un combat au tour par tour, de son début à son issue. Fait respecter toutes les règles :
/// Points de Décision, cartes, déplacement, moral, parade, coups préparés, fuite.
/// </summary>
/// <remarks>
/// <para>
/// Ne dépend pas de Godot : le même code tourne sur la machine du joueur (le client fait foi
/// en combat, notes de conception §12) et dans les tests.
/// </para>
/// <para>
/// Les actions (<see cref="TryMove"/>, <see cref="TryPlayCard"/>, <see cref="TryFlee"/>,
/// <see cref="EndTurn"/>) renvoient <c>false</c> sans rien changer si elles sont illégales :
/// l'interface peut proposer, la simulation tranche. Chaque changement publie un événement
/// sur <see cref="Events"/>, que l'affichage anime.
/// </para>
/// <para>
/// L'ordre des combattants donné au constructeur est l'ordre de jeu : le premier a
/// l'initiative (celui qui a repéré l'autre, §8.1).
/// </para>
/// </remarks>
public sealed partial class CombatSession
{
    private readonly List<Combatant> _combatants;
    private readonly HashSet<HexCoord> _exitCells;
    private readonly IRandom _random;
    private readonly List<CardUse> _cardUses = new();

    // Carte dont les effets sont en train de s'appliquer : un décès pendant ce temps est son coup de grâce.
    private CardUse? _activeUse;
    private int _currentIndex = -1;

    // Ceux dont c'est le tour (deux héros voisins dans l'ordre de jeu jouent ensemble, §12), et ceux d'entre eux qui l'ont fini.
    private readonly List<Combatant> _open = new();
    private readonly HashSet<Combatant> _ended = new();

    public CombatSession(HexMap arena, IEnumerable<Combatant> combatants, CombatRules rules, IRandom random, EventBus? events = null)
    {
        Arena = arena;
        Rules = rules;
        Events = events ?? new EventBus();
        _random = random;
        _combatants = combatants.ToList();
        _exitCells = arena.BorderCells().ToHashSet();

        if (_combatants.Count < 2)
        {
            throw new ArgumentException("Un combat demande au moins deux combattants.", nameof(combatants));
        }
    }

    /// <summary>Extrait de terrain sur lequel se joue le combat.</summary>
    public HexMap Arena { get; }

    public CombatRules Rules { get; }

    /// <summary>Événements du combat (voir <c>CombatEvents.cs</c>).</summary>
    public EventBus Events { get; }

    /// <summary>Tous les combattants, dans l'ordre de jeu (y compris morts et enfuis).</summary>
    public IReadOnlyList<Combatant> Combatants => _combatants;

    /// <summary>Cases de fuite : le bord praticable du terrain (§8.2).</summary>
    public IReadOnlySet<HexCoord> ExitCells => _exitCells;

    /// <summary>
    /// Combattant dont c'est le tour. Quand deux héros jouent ensemble : le premier qui n'a pas fini
    /// (voir <see cref="CanAct"/>).
    /// </summary>
    public Combatant? Current => _currentIndex < 0 ? null : _open.FirstOrDefault(c => c.IsActive && !_ended.Contains(c)) ?? _combatants[_currentIndex];

    /// <summary>
    /// Ce combattant peut-il agir maintenant ? Deux héros qui se suivent dans l'ordre de jeu ont leur tour en même temps :
    /// chacun compose le sien sans attendre l'autre (§12).
    /// </summary>
    public bool CanAct(Combatant combatant) => IsTurnOf(combatant);

    /// <summary>Numéro du tour de table (1 au départ).</summary>
    public int Round { get; private set; }

    /// <summary>Dégâts ajoutés à toutes les attaques quand le combat s'éternise (0 avant).</summary>
    public int Fury => Math.Max(0, Round - _freshSince - Rules.FuryAfterRound) * Rules.FuryPerRound;

    public CombatOutcome Outcome { get; private set; } = CombatOutcome.Ongoing;

    /// <summary>
    /// Camp vainqueur, une fois le combat fini (<c>null</c> pendant le combat, ou si personne ne
    /// reste debout). Utile surtout aux combats sans joueur (aventuriers, monstres entre eux).
    /// </summary>
    public Team? WinningTeam { get; private set; }

    public bool IsOver => Outcome != CombatOutcome.Ongoing;

    /// <summary>Journal des cartes jouées, dans l'ordre (pour l'XP des cartes).</summary>
    public IReadOnlyList<CardUse> CardUses => _cardUses;

    /// <summary>
    /// Phase de préparation : place un combattant sur une autre case avant le premier tour.
    /// Refusé une fois le combat commencé, ou si la case est impraticable ou occupée.
    /// </summary>
    public bool TryPlaceBeforeStart(Combatant combatant, HexCoord cell)
    {
        if (_currentIndex >= 0 || !_combatants.Contains(combatant) || !Arena.IsWalkable(cell)
            || _combatants.Any(c => c != combatant && c.Position == cell))
        {
            return false;
        }

        return Act(new PlaceStep(combatant.Id, cell.Q, cell.R), () =>
        {
            combatant.Position = cell;
            return true;
        });
    }

    /// <summary>
    /// Phase de préparation : un renfort entre dans le combat tant qu'il n'est pas lancé. Il jouera
    /// juste après <paramref name="after"/>.
    /// </summary>
    public bool TryJoinBeforeStart(Combatant newcomer, Combatant after)
    {
        int index = _combatants.IndexOf(after);
        if (_currentIndex >= 0 || index < 0 || _combatants.Contains(newcomer) || !Arena.IsWalkable(newcomer.Position)
            || _combatants.Any(c => c.Position == newcomer.Position))
        {
            return false;
        }

        _combatants.Insert(index + 1, newcomer);
        return true;
    }

    /// <summary>Distribue les mains et lance le premier tour.</summary>
    public void Start()
    {
        if (_currentIndex >= 0)
        {
            throw new InvalidOperationException("Le combat a déjà commencé.");
        }

        Begin();
        Acted?.Invoke(new StartStep());
    }

    private void Begin()
    {
        foreach (Combatant combatant in _combatants)
        {
            combatant.Cards.RefillHand(Rules.HandSize, _random);
            combatant.Reserve?.Cards.RefillHand(Rules.HandSize, _random);
            combatant.StatusWards = combatant.Perks.StatusWard;
            combatant.LastChances = combatant.Perks.Survive;
        }

        DressRoom();
        _combatants.ForEach(KindleAround);
        AdvanceTurn();
    }

    // ───────────────────────────── Aperçu (§7.10) ─────────────────────────────

    /// <summary>
    /// Copie du combat pour composer un tour sans rien changer au vrai : le joueur y essaie sa
    /// file d'actions, et l'interface lit le résultat exact (PV, parade, position, PD).
    /// </summary>
    /// <remarks>
    /// <para>
    /// La copie a son propre bus d'événements (l'écran ne les anime pas) et un hasard fixe :
    /// rien de ce qui se joue pendant le tour du joueur ne dépend du hasard qu'on cacherait
    /// (la pioche n'a lieu qu'au début d'un tour).
    /// </para>
    /// <para>
    /// Fin de tour dans la copie : le tour ne passe pas au suivant (<see cref="HasEndedTurn"/>),
    /// sinon l'aperçu dévoilerait le début du tour des monstres.
    /// </para>
    /// </remarks>
    public CombatSession CreatePreview(bool nobodyFalls = false)
    {
        var copies = _combatants.ToDictionary(c => c, c => c.CloneForPreview());
        foreach ((Combatant original, Combatant copy) in copies)
        {
            if (original.Prepared is { } strike)
            {
                // Le journal des cartes du vrai combat ne doit pas être touché par l'aperçu.
                copy.Prepared = strike with { Target = copies[strike.Target], Use = null };
            }

            copy.ComboTarget = original.ComboTarget is { } comboTarget ? copies[comboTarget] : null;
            copy.PendingCombo = original.PendingCombo is { } combo ? combo with { Target = copies[combo.Target] } : null;
        }

        var preview = new CombatSession(Arena, _combatants.Select(c => copies[c]), Rules, new SeededRandom(0))
        {
            _currentIndex = _currentIndex,
            Round = Round,
            Outcome = Outcome,
            WinningTeam = WinningTeam,
            IsPreview = true,
            NobodyFalls = nobodyFalls || NobodyFalls,
            Ground = Ground.Clone(),
            Wind = Wind,
            GrassBurns = GrassBurns,
            Damp = Damp,
            Rule = Rule,
            Goal = Goal,
            Master = Master,
            GoalState = GoalState,
            Waves = _waves,
            _nextWave = _nextWave,
            _freshSince = _freshSince,
            _casterHp = _casterHp,
            _casterRoused = _casterRoused,
            RitualStep = RitualStep,
        };
        preview._lit.UnionWith(_lit);
        foreach ((HexCoord cell, CardInstance card) in _litter)
        {
            preview._litter[cell] = card;
        }

        foreach ((HexCoord cell, TradeSpot spot) in _tradeSpots)
        {
            preview._tradeSpots[cell] = spot;
        }

        preview.CopyMaster(this);
        preview._open.AddRange(_open.Select(c => copies[c]));
        preview._ended.UnionWith(_ended.Select(c => copies[c]));
        return preview;
    }

    /// <summary>Copie créée par <see cref="CreatePreview"/>.</summary>
    public bool IsPreview { get; private init; }

    /// <summary>Son tour est-il terminé (fin de tour, fuite, carte qui finit le tour) ? Dans un aperçu, la main ne passe pas ensuite.</summary>
    public bool HasEndedTurn(Combatant combatant) => _ended.Contains(combatant);

    // ───────────────────────────── Requêtes ─────────────────────────────

    /// <summary>Adversaires encore sur le terrain.</summary>
    public IEnumerable<Combatant> EnemiesOf(Combatant combatant)
        => _combatants.Where(c => c.IsActive && c.Team != combatant.Team);

    /// <summary>
    /// Moral du combattant : bonus ou malus (ex. +0,15 = +15 %) selon l'écart avec le plus fort
    /// de ses adversaires, plus ce qui s'est passé pendant le combat (alliés tombés, chef abattu,
    /// PV bas, victimes), le tout plafonné (§7.9).
    /// </summary>
    public float MoraleOf(Combatant combatant)
    {
        int strongest = EnemiesOf(combatant).Select(e => e.Level).DefaultIfEmpty(combatant.Level).Max();
        return Math.Clamp(Rules.Morale(combatant.Level, strongest) + combatant.MoraleShift, -Rules.MoraleCap, Rules.MoraleCap);
    }

    /// <summary>Moral effondré : un monstre qui en est capable cherche à fuir (§7.9).</summary>
    public bool MoraleBroken(Combatant combatant) => MoraleOf(combatant) <= Rules.MoraleBreakThreshold;

    /// <summary>Dégâts qu'infligerait une attaque de base <paramref name="amount"/>, moral, équipement et hauteur compris, avant parade et hors coup critique.</summary>
    /// <remarks>La carte jouée compte : la magie suit la puissance magique, le reste celle de l'arme.</remarks>
    public int PreviewDamage(Combatant source, Combatant target, int amount, CardDefinition? card = null)
    {
        int force = source.Mastered(amount) + Fury + source.Power + (card is { IsMagic: true } ? source.SpellPower : source.ArmsPower(card)) + (card is null ? 0 : PerkDamage(source, target) + PincerBonus(source, source.Position, target, card)) + HeightBonus(source.Position, target.Position);
        int damage = (int)MathF.Round(force * (1f + MoraleOf(source)));
        // Arrondi au-dessus : sinon la surprise ne changerait rien aux petits coups du début.
        return Shelled(target, Math.Max(1, (StrikesFromShadow(source) ? (int)MathF.Ceiling(damage * (1f + Rules.SneakDamage)) : damage) - target.Armor));
    }

    /// <summary>L'ambre prend le reste : une part de sa vie au plus par coup.</summary>
    private static int Shelled(Combatant target, int damage)
        => target.Perks.Shell > 0 ? Math.Min(damage, Math.Max(1, (int)MathF.Ceiling(target.MaxHp * target.Perks.Shell / 100f))) : damage;

    /// <summary>Ce que l'élan et les compétences apprises ajoutent aux dégâts d'une carte.</summary>
    public int PerkDamage(Combatant source, Combatant target)
        => PerkDamage(source) + (HeightDifference(source.Position, target.Position) > 0 ? source.Perks.Heights : 0);

    /// <summary>La même chose, sans savoir encore qui sera visé (texte des cartes).</summary>
    public int PerkDamage(Combatant source)
        => (source.HasMomentum ? Rules.MomentumDamage + source.Perks.Momentum : 0)
            + (Round <= 1 ? source.Perks.Opening : 0)
            + (source.Hp <= source.MaxHp * Rules.LowHealthRatio ? source.Perks.LastStand : 0)
            + (source.TurnSteps >= Perks.StrideSteps ? source.Perks.Stride : 0)
            + (source.IsPatient ? source.Perks.Patience : 0)
            + (source.Perks.Grudge > 0 ? source.Perks.Grudge * source.Cards.Hand.Count(c => c.Definition.Kind == CardKind.Status) : 0);

    /// <summary>Ce combattant profite-t-il encore de sa surprise ? Seulement au premier tour.</summary>
    public bool StrikesFromShadow(Combatant source) => source.FromShadow && Round <= 1;

    /// <summary>Niveau de hauteur d'une case (0 hors carte).</summary>
    public int HeightOf(HexCoord cell) => Arena.TryGet(cell, out HexCell content) ? content.Height : 0;

    /// <summary>Surplomb de <paramref name="from"/> sur <paramref name="to"/> (négatif : en contrebas).</summary>
    public int HeightDifference(HexCoord from, HexCoord to) => HeightOf(from) - HeightOf(to);

    /// <summary>Dégâts en plus quand on frappe d'en haut (§7.5) ; rien vers le haut.</summary>
    public int HeightBonus(HexCoord from, HexCoord to) => Math.Max(0, HeightDifference(from, to)) * Rules.HeightDamageBonus;

    /// <summary>
    /// Portée maximale réelle d'une carte : le surplomb allonge les attaques à distance, tirer
    /// vers le haut les raccourcit (§7.5). La mêlée n'est pas concernée.
    /// </summary>
    public int EffectiveMaxRange(CardDefinition card, HexCoord from, HexCoord to)
        => card.MaxRange <= 1 ? card.MaxRange : Math.Max(card.MinRange, card.MaxRange + HeightDifference(from, to) * Rules.HeightRangeBonus);

    /// <summary>Coût réel d'une carte pour ce combattant (statuts compris).</summary>
    public int CardCost(Combatant combatant, CardInstance card)
    {
        if (card.Definition.Kind != CardKind.Attack)
        {
            return card.Definition.Cost;
        }

        int cost = Math.Max(0, card.Definition.Cost + combatant.AttackCostBonus - (combatant.HasMomentum ? combatant.Perks.Ease : 0));
        int less = (combatant.Perks.Has(HeroPower.QuickStart) && !combatant.HasAttacked ? 1 : 0)
            + (combatant.Perks.Has(HeroPower.ColdBlood) && combatant.Hp * 3 < combatant.MaxHp ? 1 : 0)
            // L'autre main suit d'elle-même : le deuxième coup, et lui seul.
            + (combatant.HasTwoBlades && combatant.AttacksMade == 1 && card.Definition is { IsMagic: false, ItemId: null, MaxRange: <= 1 } ? 1 : 0);
        // Un pouvoir allège une attaque, il ne l'offre jamais.
        return less == 0 ? cost : Math.Max(Math.Min(1, cost), cost - less);
    }

    /// <summary>Une carte jouée depuis <paramref name="from"/> peut-elle atteindre <paramref name="target"/> ?</summary>
    public bool CanTargetFrom(CardDefinition card, HexCoord from, Combatant target)
    {
        int distance = from.DistanceTo(target.Position);
        return distance >= card.MinRange
            && distance <= EffectiveMaxRange(card, from, target.Position)
            && (!card.RequiresLineOfSight || Sees(from, target.Position))
            && SeesFrom(from, target);
    }

    /// <summary>Cibles légales de la carte, depuis la position actuelle du combattant.</summary>
    public IEnumerable<Combatant> ValidTargets(Combatant combatant, CardInstance card)
        => card.Definition.Targeting == CardTargeting.Enemy
            ? EnemiesOf(combatant).Where(e => CanTargetFrom(card.Definition, combatant.Position, e))
            : Enumerable.Empty<Combatant>();

    /// <summary>Le combattant peut-il jouer cette carte maintenant (tour, PD, cible) ?</summary>
    public bool CanPlay(Combatant combatant, CardInstance card)
        => IsTurnOf(combatant)
            && !card.Definition.IsDead
            && !AlreadyPreparing(combatant, card.Definition)
            && combatant.Cards.Holds(card)
            && CardCost(combatant, card) <= combatant.DecisionPoints
            && HasManaFor(combatant, card.Definition)
            && (card.Definition.Targeting == CardTargeting.Self || ValidTargets(combatant, card).Any());

    /// <summary>Un seul coup préparé à la fois : le second effacerait le premier.</summary>
    /// <summary>Reste-t-il assez de mana pour ce sort ? (Toujours vrai pour qui n'en compte pas.)</summary>
    public static bool HasManaFor(Combatant combatant, CardDefinition card) => combatant.Mana is not { } mana || card.ManaCost <= mana;

    private static bool AlreadyPreparing(Combatant combatant, CardDefinition card)
        => (combatant.Prepared is not null && card.Effects.OfType<PrepareStrikeEffect>().Any())
            || (combatant.Brace is { Lasts: true } && card.Effects.Any(e => e is LyingInWaitEffect or BraceEffect));

    /// <summary>
    /// Nombre de cases encore possibles ce tour, statuts compris (Crachat : chacune compte double). Tant qu'il lui reste
    /// un pas, un combattant englué peut toujours avancer d'une case.
    /// </summary>
    public int MaxSteps(Combatant combatant) => Slowed(combatant, combatant.StepsLeft);

    /// <summary>Cases qu'il pourrait parcourir si son tour commençait maintenant.</summary>
    public int ExpectedSteps(Combatant combatant) => Slowed(combatant, combatant.Pace + combatant.Perks.FreeSteps);

    private static int Slowed(Combatant combatant, int steps) => steps <= 0 ? 0 : Math.Max(1, steps / combatant.MoveCostMultiplier);

    /// <summary>PD que recevrait le combattant si son tour commençait maintenant (moral et réserve compris).</summary>
    public int ExpectedDecisionPoints(Combatant combatant)
        => Math.Max(1, combatant.BaseDecisionPoints + (int)MathF.Round(combatant.BaseDecisionPoints * MoraleOf(combatant)) + combatant.CarriedDecisionPoints - combatant.LostDecisionPoints + (combatant.Perks.Pact > 0 ? 1 : 0));

    /// <summary>Case occupée par un autre combattant encore sur le terrain ?</summary>
    public bool IsOccupied(HexCoord cell, Combatant? except = null)
        => _combatants.Any(c => c != except && c.IsActive && c.Position == cell);

    /// <summary>Acculé : plus une seule case libre autour de lui. Il encaissera ce qu'on lui prépare.</summary>
    public bool IsCornered(Combatant combatant)
        => CellsWithin(combatant, 2).Count <= 1;

    /// <summary>Cases atteignables ce tour, avec leur nombre de pas.</summary>
    public Dictionary<HexCoord, int> ReachableCells(Combatant combatant)
        => CellsWithin(combatant, MaxSteps(combatant));

    /// <summary>Chemin vers la case, en contournant les autres combattants (<c>null</c> si impossible).</summary>
    public List<HexCoord>? PathTo(Combatant combatant, HexCoord destination)
        => HexPathfinder.FindPath(Arena, combatant.Position, destination, TravelOf(combatant));

    // ───────────────────────────── Actions ─────────────────────────────

    /// <summary>Déplace le combattant jusqu'à <paramref name="destination"/> avec les pas qui lui restent.</summary>
    public bool TryMove(Combatant combatant, HexCoord destination) => Act(new MoveStep(combatant.Id, destination.Q, destination.R), () => Move(combatant, destination));

    private bool Move(Combatant combatant, HexCoord destination)
    {
        if (!IsTurnOf(combatant) || PathTo(combatant, destination) is not { Count: > 0 } path)
        {
            return false;
        }

        int steps = StepsOf(combatant, path);
        if (steps > MaxSteps(combatant))
        {
            return false;
        }

        // Un enchaînement dont on n'a pas joué le QTE est perdu dès l'action suivante.
        combatant.PendingCombo = null;
        combatant.StepsLeft = Math.Max(0, combatant.StepsLeft - (steps * combatant.MoveCostMultiplier));
        combatant.MovesThisTurn++;
        WalkThrough(combatant, path);
        return true;
    }

    /// <summary>
    /// Suit un chemin. Le feu mord à chaque case qui brûle : on peut tomber en route. Une lance en arrêt
    /// coupe la marche au premier pas qui s'en approche.
    /// </summary>
    private void WalkThrough(Combatant combatant, List<HexCoord> path)
    {
        (int stop, Combatant? spear) = MeetBrace(combatant, path);
        path = spear is null ? path : path.GetRange(0, stop + 1);
        int bite = FireDamage(combatant);
        int burns = 0;
        for (int i = 0; i < path.Count; i++)
        {
            burns += Burns(combatant, path[i]) ? 1 : 0;
            if (burns * bite >= combatant.Hp)
            {
                path = path.GetRange(0, i + 1);
                spear = null;
                break;
            }
        }

        HexCoord from = combatant.Position;
        combatant.Position = path[^1];
        combatant.StepsMoved += path.Count;
        combatant.TurnSteps += path.Count;
        Events.Publish(new CombatantMovedEvent(combatant, path, from));
        KindleAround(combatant);
        for (int i = 0; i < burns; i++)
        {
            Harm(combatant, TerrainHarm.Fire, bite);
        }

        PickUpAlong(combatant, path);
        if (spear?.Brace is not null && combatant.IsActive && !IsOver)
        {
            Release(spear, combatant);
        }
    }

    /// <summary>Le coup qui attendait part.</summary>
    private void Release(Combatant waiting, Combatant struck)
    {
        Brace brace = waiting.Brace!;
        waiting.Brace = null;
        Events.Publish(new BraceStruckEvent(waiting, struck, brace.Card));
        // Le coup de grâce éventuel revient à la carte qui a mis l'arme en attente.
        (CardUse? before, _activeUse) = (_activeUse, brace.Use);
        DealDamage(waiting, struck, brace.Amount, card: brace.Card);
        if (brace.Daze > 0 && struck.IsActive && !IsOver)
        {
            Daze(struck, brace.Daze);
        }

        if (brace.Push > 0 && struck.IsActive && !IsOver)
        {
            Push(waiting, struck, brace.Push);
        }

        _activeUse = before;
    }

    /// <summary>Il vacille : ses PD s'en vont tout de suite si c'est son tour, au suivant sinon.</summary>
    private void Daze(Combatant struck, int points)
    {
        if (!IsTurnOf(struck))
        {
            Rob(struck, points);
            return;
        }

        int lost = Math.Min(points, struck.DecisionPoints);
        struck.DecisionPoints -= lost;
        Events.Publish(new PointsRobbedEvent(struck, lost));
    }

    /// <summary>
    /// Un coup entièrement arrêté par la garde se paie : l'attaquant à portée reçoit la riposte, ou recule. Elle ne sert
    /// qu'une fois.
    /// </summary>
    private void Retort(Combatant target, Combatant source)
    {
        if (target.Riposte is not { } riposte || !target.IsActive || !source.IsActive || source.Team == target.Team || IsOver || source.Position.DistanceTo(target.Position) > riposte.Reach)
        {
            return;
        }

        target.Riposte = null;
        Events.Publish(new RiposteEvent(target, source));
        if (riposte.Damage > 0)
        {
            DealDamage(target, source, riposte.Damage);
        }

        if (riposte.Push > 0 && source.IsActive && !IsOver)
        {
            Push(target, source, riposte.Push);
        }
    }

    /// <summary>Premier pas de ce chemin qui s'approche d'une lance ennemie en arrêt, et qui la tient.</summary>
    private (int Step, Combatant? Spear) MeetBrace(Combatant walker, List<HexCoord> path)
    {
        List<Combatant> spears = EnemiesOf(walker).Where(e => e.Brace is not null).OrderBy(e => e.Id).ToList();
        HexCoord last = walker.Position;
        for (int i = 0; spears.Count > 0 && i < path.Count; i++)
        {
            if (spears.FirstOrDefault(s => WalksInto(s, last, path[i])) is { } spear)
            {
                return (i, spear);
            }

            last = path[i];
        }

        return (path.Count, null);
    }

    private bool WalksInto(Combatant spear, HexCoord from, HexCoord to)
        => to.DistanceTo(spear.Position) is var left && left <= spear.Brace!.Reach && left < from.DistanceTo(spear.Position) && HexPathfinder.HasLineOfSight(Arena, spear.Position, to);

    /// <summary>Ce que coûterait d'aller sur cette case, lances en arrêt comprises (l'IA y regarde à deux fois). Un coup préparé, lui, ne se devine pas.</summary>
    public int BraceToll(Combatant walker, HexCoord cell)
        => EnemiesOf(walker).Where(e => e.Brace is { Lasts: false } && WalksInto(e, walker.Position, cell)).Sum(e => PreviewDamage(e, walker, e.Brace!.Amount, e.Brace.Card));

    /// <summary>Joue une carte de la main sur <paramref name="target"/> (ignoré pour une carte sans cible).</summary>
    /// <param name="combatant">Celui qui la joue.</param>
    /// <param name="card">La carte.</param>
    /// <param name="target">Sa cible (<c>null</c> : soi-même).</param>
    /// <param name="press">Dernière attaque de son tour : elle ouvre un coup appuyé (§7.11 bis).</param>
    public bool TryPlayCard(Combatant combatant, CardInstance card, Combatant? target, bool press = false)
        => Act(StepOf(combatant, card, target) with { Press = press }, () => PlayCard(combatant, card, target, press));

    private bool PlayCard(Combatant combatant, CardInstance card, Combatant? target, bool press)
    {
        if (!IsTurnOf(combatant) || !combatant.Cards.Holds(card))
        {
            return false;
        }

        CardDefinition definition = card.Definition;
        int cost = CardCost(combatant, card);
        if (cost > combatant.DecisionPoints || !HasManaFor(combatant, definition) || AlreadyPreparing(combatant, definition))
        {
            return false;
        }

        if (definition.Targeting == CardTargeting.Enemy)
        {
            if (target is { IsActive: false } gone && gone.Team != combatant.Team)
            {
                return Waste(combatant, card, gone, cost);
            }

            if (target is null || !target.IsActive || target.Team == combatant.Team || !CanTargetFrom(definition, combatant.Position, target))
            {
                return false;
            }
        }
        else
        {
            target = null;
        }

        // Il était déjà au contact et il frappe : le coup préparé part avant le sien.
        if (target?.Brace is { Lasts: true } waiting && definition.Kind == CardKind.Attack && combatant.Position.DistanceTo(target.Position) <= waiting.Reach)
        {
            Release(target, combatant);
            // Tombé, repoussé trop loin ou trop sonné : son coup ne part pas, et ne lui coûte rien.
            if (IsOver || !combatant.IsActive || !target.IsActive || cost > combatant.DecisionPoints || !CanTargetFrom(definition, combatant.Position, target))
            {
                return true;
            }
        }

        // « Protège-moi » : un allié à côté du héros prend le coup à sa place, une fois par tour.
        // Une grosse bête fait de même pour les siens, sans qu'on le lui demande.
        if (target is not null && definition.Kind == CardKind.Attack && GuardOf(target, combatant) is { } guard)
        {
            guard.GuardedRound = Round;
            Events.Publish(new AllyGuardedEvent(guard, target));
            target = guard;
        }

        _unmoved = null;
        combatant.PendingCombo = null;
        combatant.DecisionPoints -= cost;
        combatant.SpendMana(definition.ManaCost);
        // Retirée de la main AVANT les effets : jouer un statut supprime aussitôt son effet passif.
        combatant.Cards.RemovePlayed(card);
        Events.Publish(new CardPlayedEvent(combatant, definition, target));

        // Avant les effets : la carte peut repousser la cible, ou la tuer.
        Combatant? behind = target is not null && combatant.Perks.Has(HeroPower.Pierce) ? Behind(combatant, target) : null;
        var use = new CardUse(combatant, definition, target) { FromReserve = combatant.UsesReserve, FromAbove = target is not null && HeightDifference(combatant.Position, target.Position) > 0 };
        _cardUses.Add(use);
        _activeUse = use;
        try
        {
            foreach (ICardEffect effect in Dodges(combatant, target, definition) ? System.Array.Empty<ICardEffect>() : definition.Effects)
            {
                effect.Apply(this, combatant, target, definition);
                if (IsOver)
                {
                    return true;
                }
            }
        }
        finally
        {
            _activeUse = null;
            // Une réaction prévue pour une carte qui n'a finalement pas frappé ne traîne pas.
            if (target is not null)
            {
                target.PendingDefense = DefenseOutcome.None;
            }
        }

        if (definition.Kind == CardKind.Attack && target is not null)
        {
            if (!combatant.HasAttacked)
            {
                Crackle(combatant, target);
            }

            combatant.AttacksMade++;
            FollowThrough(combatant, target, definition, behind);
            if (IsOver)
            {
                return true;
            }
        }

        combatant.HasPlayed |= definition.ItemId is null;
        combatant.OnGuard |= definition.IsGuard;

        // L'élan d'un changement d'arme sert à une seule carte, tous ses coups compris.
        combatant.HasMomentum &= definition.Kind != CardKind.Attack;
        combatant.IsPatient &= definition.Kind != CardKind.Attack;
        combatant.HasAttacked |= definition.Kind == CardKind.Attack;
        combatant.GaveItselfAway |= definition.Kind == CardKind.Attack;
        TrackCombo(combatant, definition, target);
        // Un seul anneau à la fois : si la carte termine un enchaînement, c'est lui qui se joue.
        if (press && !combatant.HasPressed && combatant.PendingCombo is null && !definition.EndsTurn && target is { IsActive: true } && ComboDefinition.Press(definition, Rules) is { } blow)
        {
            combatant.HasPressed = true;
            combatant.PendingCombo = new PendingCombo(blow, target);
        }

        if (definition.EndsTurn)
        {
            EndTurn(combatant);
        }

        return true;
    }

    /// <summary>Les pouvoirs qui prolongent une attaque (§6.2 bis) : le coup double, et le coup qui traverse.</summary>
    private void FollowThrough(Combatant source, Combatant target, CardDefinition card, Combatant? behind)
    {
        int strength = card.Effects.OfType<DamageEffect>().Sum(e => e.Amount * e.Hits);
        if (strength <= 0)
        {
            return;
        }

        if (source.Perks.Has(HeroPower.ThirdBlow) && source.AttacksMade == 3 && target.IsActive)
        {
            Credited(source, () => DealDamage(source, target, (strength + 1) / 2));
        }

        if (behind is { IsActive: true } && !IsOver)
        {
            Credited(source, () => DealDamage(source, behind, (strength + 2) / 3));
        }
    }

    /// <summary>L'ennemi placé juste derrière la cible, dans l'axe du coup.</summary>
    private Combatant? Behind(Combatant source, Combatant target)
    {
        int distance = source.Position.DistanceTo(target.Position);
        if (distance == 0)
        {
            return null;
        }

        double step = (distance + 1.0) / distance;
        HexCoord cell = HexCoord.Round(source.Position.Q + ((target.Position.Q - source.Position.Q) * step), source.Position.R + ((target.Position.R - source.Position.R) * step));
        return EnemiesOf(source).FirstOrDefault(e => e != target && e.IsActive && e.Position == cell);
    }

    /// <summary>Un coup offert compte pour la dernière carte jouée : ce qu'il abat, c'est elle qui l'a abattu.</summary>
    private void Credited(Combatant source, Action blow)
    {
        CardUse? before = _activeUse;
        _activeUse = before ?? _cardUses.LastOrDefault(u => u.Source == source);
        try
        {
            blow();
        }
        finally
        {
            _activeUse = before;
        }
    }

    /// <summary>Peut-il sortir l'arme de son dos maintenant ?</summary>
    public bool CanSwapWeapon(Combatant combatant)
        => IsTurnOf(combatant) && combatant.Reserve is not null && !combatant.SwappedThisTurn && combatant.DecisionPoints >= SwapCostOf(combatant);

    /// <summary>Prix d'un changement d'arme pour ce combattant.</summary>
    public int SwapCostOf(Combatant combatant) => Math.Max(0, Rules.SwapCost - combatant.Perks.SwapDiscount);

    /// <summary>
    /// Change d'arme : les cartes de l'autre arme remplacent celles qu'il a en main, et sa prochaine attaque de ce tour
    /// gagne <see cref="CombatRules.MomentumDamage"/> dégâts.
    /// </summary>
    public bool TrySwapWeapon(Combatant combatant) => Act(new SwapStep(combatant.Id), () => SwapWeapon(combatant));

    private bool SwapWeapon(Combatant combatant)
    {
        if (!CanSwapWeapon(combatant) || combatant.Reserve is not { } reserve)
        {
            return false;
        }

        ResetCombo(combatant);
        combatant.DecisionPoints -= SwapCostOf(combatant);
        combatant.ExchangeWeapons(reserve);
        combatant.SwappedThisTurn = true;
        combatant.HasMomentum = true;
        Events.Publish(new WeaponSwappedEvent(combatant));
        Flaunt(combatant);
        return true;
    }

    /// <summary>
    /// Déclare la fuite depuis une case de sortie. Elle réussit si le fuyard y est encore à son prochain tour, sans
    /// avoir été touché (§8.2). Un joueur la paie en PD et peut se couvrir avec ce qui lui reste ; un monstre y passe
    /// son tour entier.
    /// </summary>
    public bool TryFlee(Combatant combatant) => Act(new FleeStep(combatant.Id), () => Flee(combatant));

    /// <summary>PD qu'un joueur dépense pour fuir : la moitié d'un tour, de quoi garder une parade (choix de l'auteur, 29/12/2026).</summary>
    public const int FleeCost = 5;

    private bool Flee(Combatant combatant)
    {
        bool pays = combatant.Ai is null;
        if (!IsTurnOf(combatant) || combatant.IsFleeing || !_exitCells.Contains(combatant.Position) || (pays && combatant.DecisionPoints < FleeCost))
        {
            return false;
        }

        combatant.DecisionPoints -= pays ? FleeCost : 0;

        combatant.IsFleeing = true;
        Events.Publish(new FleeAttemptedEvent(combatant));
        if (!pays)
        {
            EndTurn(combatant);
        }

        return true;
    }

    /// <summary>Termine le tour : les PD non dépensés sont perdus, sauf ceux que l'entraînement permet de garder.</summary>
    public bool EndTurn(Combatant combatant) => Act(new EndTurnStep(combatant.Id), () => FinishTurn(combatant));

    private bool FinishTurn(Combatant combatant)
    {
        if (!IsTurnOf(combatant))
        {
            return false;
        }

        if (combatant.Perks.Spare > 0 && Math.Min(combatant.DecisionPoints, Perks.SpareLimit) is > 0 and var spared)
        {
            combatant.Block += spared * combatant.Perks.Spare;
            Events.Publish(new BlockGainedEvent(combatant, spared * combatant.Perks.Spare));
        }

        if (combatant.Perks.Rooted > 0 && combatant.TurnSteps == 0 && combatant.Hp < combatant.MaxHp)
        {
            Heal(combatant, combatant.Perks.Rooted);
        }

        combatant.IsPatient = !combatant.HasAttacked;
        combatant.CarriedDecisionPoints = Math.Min(Math.Max(0, combatant.DecisionPoints), combatant.KeptDecisionPoints);
        ResetCombo(combatant);
        combatant.DecisionPoints = 0;
        combatant.StepsLeft = 0;
        combatant.MovesThisTurn = 0;
        combatant.SwappedThisTurn = false;
        combatant.HasMomentum = false;
        combatant.TookHeart = false;
        combatant.HasOpening = false;
        _ended.Add(combatant);
        if (!IsPreview && !_open.Any(IsTurnOf))
        {
            AdvanceTurn();
        }

        return true;
    }

    /// <summary>
    /// Joue le coup offert par l'enchaînement en attente (§7.11), selon le résultat du QTE décidé
    /// par l'interface. Un raté ne coûte que le bonus.
    /// </summary>
    /// <returns><c>false</c> s'il n'y avait pas d'enchaînement à résoudre (ou plus de cible).</returns>
    public bool ResolveCombo(Combatant combatant, ComboOutcome outcome) => Act(new ComboStep(combatant.Id, outcome), () => Chain(combatant, outcome));

    private bool Chain(Combatant combatant, ComboOutcome outcome)
    {
        if (combatant.PendingCombo is not { } pending)
        {
            return false;
        }

        combatant.PendingCombo = null;
        if (!IsTurnOf(combatant) || !pending.Target.IsActive)
        {
            return false;
        }

        int amount = outcome switch
        {
            ComboOutcome.Perfect => pending.Combo.PerfectDamage,
            ComboOutcome.Hit => pending.Combo.Damage,
            _ => 0,
        };
        Events.Publish(new ComboResolvedEvent(combatant, pending.Target, pending.Combo, outcome));
        if (amount > 0)
        {
            int more = !pending.Combo.IsPress ? combatant.Perks.Combo : combatant.Perks.Press + (combatant.Perks.Has(HeroPower.HeavyPress) ? (amount + 1) / 2 : 0);
            Credited(combatant, () => DealDamage(combatant, pending.Target, amount + more));
        }

        return true;
    }

    /// <summary>
    /// Ce coup peut-il être appuyé ? Seulement s'il y a une ouverture : on vient de parer, ou la cible vacille. Un coup
    /// ordinaire part tout seul (demande de l'auteur, 31/12/2026 : c'était à chaque tour).
    /// </summary>
    public static bool CanPress(Combatant attacker, Combatant target) => attacker.HasOpening || target.IsShaken;

    /// <summary>
    /// Suit la suite de cartes du tour pour repérer un enchaînement. Les cartes sur soi (parade…)
    /// entrent dans la suite sans changer de cible ; une carte sur une autre cible repart de zéro.
    /// Les déplacements ne cassent pas la suite : seule la fin du tour l'efface.
    /// </summary>
    private void TrackCombo(Combatant combatant, CardDefinition card, Combatant? target)
    {
        if (combatant.Combos.Count == 0 || card.ItemId is not null)
        {
            return;
        }

        if (target is not null && combatant.ComboTarget is not null && combatant.ComboTarget != target)
        {
            combatant.ComboChainList.Clear();
        }

        if (target is not null)
        {
            combatant.ComboTarget = target;
        }

        combatant.ComboChainList.Add(card.Gesture);
        if (target is null || !target.IsActive || ComboDefinition.Match(combatant.Combos, combatant.ComboChainList) is not { } combo)
        {
            return;
        }

        // Une carte ne sert qu'à un enchaînement : la suite repart de zéro.
        combatant.ComboChainList.Clear();
        combatant.ComboTarget = null;
        combatant.PendingCombo = new PendingCombo(combo, target);
        Events.Publish(new ComboTriggeredEvent(combatant, target, combo));
    }

    private static void ResetCombo(Combatant combatant)
    {
        combatant.ComboChainList.Clear();
        combatant.ComboTarget = null;
        combatant.PendingCombo = null;
    }

    // ─────────────────── Opérations utilisées par les effets de cartes ───────────────────

    /// <summary>
    /// Réaction défensive du joueur (§7.11), décidée par l'interface juste avant l'attaque
    /// ennemie : elle s'applique au prochain coup reçu d'un adversaire, puis disparaît.
    /// </summary>
    public void SetDefense(Combatant defender, DefenseOutcome outcome) => Act(new DefenseStep(defender.Id, outcome), () => React(defender, outcome));

    private static bool React(Combatant defender, DefenseOutcome outcome)
    {
        defender.PendingDefense = outcome;
        return true;
    }

    /// <summary>
    /// Case où le défenseur sauterait pour esquiver cette carte (<c>null</c> : esquive impossible). Il s'écarte de
    /// l'attaquant, sans sauter dans le feu, ni dans une toile, ni monter une marche.
    /// </summary>
    /// <remarks>
    /// On n'esquive ni un souffle ou un balayage (il couvre aussi la case d'à côté), ni les pieds pris dans une toile.
    /// </remarks>
    public HexCoord? DodgeCell(Combatant attacker, Combatant defender, CardDefinition card)
    {
        if (defender.IsHeavy || card.Effects.Any(e => e is AreaDamageEffect) || StepsInto(defender, defender.Position) > 1
            || defender.Cards.Hand.Any(c => c.Definition.InHandMoveCostMultiplier > 1))
        {
            return null;
        }

        return defender.Position.Neighbors()
            .Where(c => CanStand(c) && !IsOccupied(c) && !Burns(defender, c) && StepsInto(defender, c) == 1 && HeightDifference(c, defender.Position) <= 0)
            .OrderByDescending(c => c.DistanceTo(attacker.Position))
            .ThenBy(c => c.Q).ThenBy(c => c.R)
            .Select(c => (HexCoord?)c)
            .FirstOrDefault();
    }

    /// <summary>Joue l'esquive prévue : vrai si la carte part dans le vide.</summary>
    private bool Dodges(Combatant attacker, Combatant? defender, CardDefinition card)
    {
        if (defender is not { PendingDefense: DefenseOutcome.Dodged } || attacker.Team == defender.Team)
        {
            return false;
        }

        // Réussie ou non, la réaction est consommée ; sans place où aller, le coup porte normalement.
        defender.PendingDefense = DefenseOutcome.None;
        if (DodgeCell(attacker, defender, card) is not { } cell)
        {
            return false;
        }

        defender.Position = cell;
        defender.HasOpening = true;
        Events.Publish(new DodgedEvent(defender, attacker, cell));
        if (defender.IsFleeing && !_exitCells.Contains(cell))
        {
            defender.IsFleeing = false;
            Events.Publish(new FleeFailedEvent(defender));
        }

        return true;
    }

    /// <summary>Chance de coup critique de cette carte, sur 100.</summary>
    public static int CritChance(Combatant source, CardDefinition? card) => Math.Clamp(source.CritChance + (card?.CritBonus ?? 0), 0, 100);

    /// <summary>
    /// Inflige des dégâts : moral, coup critique, puis parade, puis PV. Un aperçu ne tire jamais de
    /// critique : il montre ce qui est sûr, le critique est une bonne surprise.
    /// </summary>
    public void DealDamage(Combatant source, Combatant target, int amount, bool ignoresBlock = false, CardDefinition? card = null)
    {
        if (!target.IsActive)
        {
            return;
        }

        int damage = Rolled(target, PreviewDamage(source, target, amount, card), card);
        int chance = CritChance(source, card);
        bool critical = !IsPreview && chance > 0 && _random.Next(0, 100) < chance;
        if (critical)
        {
            damage = Shelled(target, Math.Max(damage + 1, (int)MathF.Round(damage * Rules.CritMultiplier)));
        }

        if (card is not null && PincerBonus(source, source.Position, target, card) > 0)
        {
            Events.Publish(new PincerEvent(source, target));
        }

        DefenseOutcome defense = ConsumeDefense(source, target);
        if (defense != DefenseOutcome.None)
        {
            int kept = defense switch
            {
                DefenseOutcome.Perfect => 0,
                DefenseOutcome.Parried => (int)MathF.Round(damage * Rules.ParryDamageFactor),
                DefenseOutcome.DodgeFailed => (int)MathF.Ceiling(damage * Rules.FailedDodgeFactor),
                _ => damage,
            };
            Events.Publish(new DefenseResolvedEvent(target, source, defense, Math.Max(0, damage - kept)));
            damage = kept;
        }

        int blocked = ignoresBlock ? 0 : Math.Min(target.Block, damage);
        target.Block -= blocked;
        damage -= blocked;
        bool saved = damage >= target.Hp && target.LastChances > 0;
        target.Hp = saved ? 1 : LifeAfter(target, damage);
        Events.Publish(new DamageDealtEvent(source, target, damage, blocked, critical && damage > 0));
        if (saved)
        {
            target.LastChances--;
            Events.Publish(new SurvivedEvent(target));
        }

        // Une parade qui absorbe tout couvre la fuite : seul un vrai coup la fait échouer.
        if (damage > 0 && target.IsFleeing)
        {
            target.IsFleeing = false;
            Events.Publish(new FleeFailedEvent(target));
        }

        _unmoved = defense == DefenseOutcome.Perfect ? target : _unmoved;
        AfterWound(target);
        if (damage > 0 && target.Perks.Thorns > 0 && source.Team != target.Team && source.Position.DistanceTo(target.Position) <= 1)
        {
            Harm(source, TerrainHarm.Thorns, target.Perks.Thorns);
        }

        // Parade parfaite : le défenseur riposte aussitôt (sa réaction est déjà consommée,
        // la riposte ne peut donc pas être parée à son tour).
        if (defense == DefenseOutcome.Perfect && target.IsActive && source.IsActive && Rules.PerfectCounterDamage > 0)
        {
            DealDamage(target, source, Rules.PerfectCounterDamage + target.Perks.Counter);
        }

        if (defense == DefenseOutcome.Perfect && target.IsActive)
        {
            Answer(target);
        }

        if (damage == 0 && (blocked > 0 || defense is DefenseOutcome.Parried or DefenseOutcome.Perfect))
        {
            Retort(target, source);
        }
    }

    /// <summary>Les pouvoirs d'une parade parfaite (§6.2 bis).</summary>
    private void Answer(Combatant hero)
    {
        if (hero.Perks.Has(HeroPower.ParryPoints) && !hero.HasParried)
        {
            hero.HasParried = true;
            hero.CarriedDecisionPoints += HeroPowers.ParryPoints;
        }

        if (hero.Perks.Has(HeroPower.Shockwave))
        {
            foreach (Combatant near in EnemiesOf(hero).Where(e => e.IsActive && e.Position.DistanceTo(hero.Position) == 1).OrderBy(e => hero.Position.ClockTo(e.Position)).ToList())
            {
                Harm(near, TerrainHarm.Shock, HeroPowers.ShockwaveDamage);
            }
        }
    }

    /// <summary>Après une perte de PV : il vacille s'il est très blessé, ou il tombe.</summary>
    private void AfterWound(Combatant target)
    {
        if (target.IsAlive && !target.IsShaken && target.Hp <= target.MaxHp * Rules.LowHealthRatio)
        {
            target.IsShaken = true;
            ShiftMorale(target, -Rules.LowHealthMorale);
        }

        if (!target.IsAlive)
        {
            Kill(target);
        }
    }

    /// <summary>Réaction en attente du défenseur, si le coup vient d'un adversaire ; consommée.</summary>
    private static DefenseOutcome ConsumeDefense(Combatant source, Combatant target)
    {
        if (source.Team == target.Team || target.PendingDefense == DefenseOutcome.None)
        {
            return DefenseOutcome.None;
        }

        DefenseOutcome outcome = target.PendingDefense;
        target.PendingDefense = DefenseOutcome.None;
        target.HasOpening |= outcome is DefenseOutcome.Parried or DefenseOutcome.Perfect;
        return outcome;
    }

    /// <summary>Rend des PV, sans dépasser le maximum.</summary>
    public void Heal(Combatant combatant, int amount)
    {
        if (_activeUse?.Card.ItemId is not null)
        {
            amount += (int)MathF.Round(amount * combatant.Perks.Remedies / 100f);
        }

        int healed = Math.Min(amount, combatant.MaxHp - combatant.Hp);
        combatant.Hp += healed;
        Events.Publish(new HealedEvent(combatant, healed));
    }

    /// <summary>Débarrasse le combattant de cartes de statut.</summary>
    public void CureStatus(Combatant combatant, int count)
        => Events.Publish(new StatusCuredEvent(combatant, combatant.Cards.RemoveStatus(count)));

    /// <summary>Aiguise l'arme pour le reste du combat (deux aiguisages ne s'ajoutent pas).</summary>
    public void Sharpen(Combatant combatant, int amount)
    {
        combatant.Edge = Math.Max(combatant.Edge, amount);
        Events.Publish(new WeaponSharpenedEvent(combatant, combatant.Edge));
    }

    public void AddBlock(Combatant combatant, int amount)
    {
        amount += amount > 0 ? combatant.Perks.Block : 0;
        combatant.Block += amount;
        Events.Publish(new BlockGainedEvent(combatant, amount));
    }

    /// <summary>
    /// Charge (§9, gros monstre) : le combattant fonce en ligne droite vers la cible et s'arrête
    /// au contact, ou avant le premier obstacle (arbre, rocher, autre combattant). Le déplacement
    /// est gratuit : c'est la carte qui le paie.
    /// </summary>
    /// <returns>Vrai si le chargeur finit au contact de la cible.</returns>
    public bool Charge(Combatant source, Combatant target)
    {
        List<HexCoord> path = ChargePath(source.Position, target);
        if (path.Count > 0)
        {
            WalkThrough(source, path);
        }

        return source.IsActive && source.Position.DistanceTo(target.Position) <= 1;
    }

    /// <summary>Cases que parcourrait une charge depuis <paramref name="from"/> (sans la case de départ).</summary>
    public List<HexCoord> ChargePath(HexCoord from, Combatant target)
    {
        var path = new List<HexCoord>();
        foreach (HexCoord cell in HexCoord.Line(from, target.Position).Skip(1))
        {
            if (cell == target.Position || !CanStand(cell) || IsOccupied(cell))
            {
                break;
            }

            path.Add(cell);
        }

        return path;
    }

    public void PrepareStrike(Combatant source, Combatant target, int amount, CardDefinition card)
    {
        source.Prepared = new PreparedStrike(target, amount, card, _activeUse);
        Events.Publish(new StrikePreparedEvent(source, target, card));
    }

    /// <summary>Met la lance en arrêt jusqu'au prochain tour du porteur, ou l'arme en attente du premier venu.</summary>
    public void RaiseBrace(Combatant source, int amount, CardDefinition card, int reach = 2, bool lasts = false)
        => RaiseBrace(source, new Brace(amount, card) { Reach = reach, Lasts = lasts });

    /// <summary>L'arme attend, avec tout ce que ce coup-là fait de plus.</summary>
    public void RaiseBrace(Combatant source, Brace brace)
    {
        source.Brace = brace with { Use = _activeUse };
        Events.Publish(new BraceRaisedEvent(source, brace.Card));
    }

    public void AddStatusCard(Combatant target, CardDefinition statusCard, PileDestination destination)
    {
        if (target.StatusWards > 0)
        {
            target.StatusWards--;
            Events.Publish(new StatusWardedEvent(target));
            return;
        }

        PileDestination actual = target.Cards.Add(new CardInstance(statusCard), destination, Rules.HandSize, _random);
        Events.Publish(new StatusCardAddedEvent(target, statusCard, actual));
    }

    // ───────────────────────────── Déroulement ─────────────────────────────

    private bool IsTurnOf(Combatant combatant) => !IsOver && combatant.IsActive && !_ended.Contains(combatant) && _open.Contains(combatant);

    /// <summary>Passe au prochain combattant encore en jeu et commence son tour.</summary>
    private void AdvanceTurn()
    {
        _open.Clear();
        _ended.Clear();
        while (!IsOver)
        {
            _currentIndex = (_currentIndex + 1) % _combatants.Count;
            if (_currentIndex == 0)
            {
                IReadOnlyList<HexCoord> rising = NextFlood();
                IReadOnlyList<HexCoord> falling = NextEmbers();
                Round++;
                if (Round > 1)
                {
                    AgeGround();
                    RaiseWater(rising);
                    DropEmbers(falling);
                }

                KeepGoal();
                if (IsOver)
                {
                    return;
                }
            }

            Combatant next = _combatants[_currentIndex];
            if (!next.IsActive || !BeginTurn(next))
            {
                continue;
            }

            _open.Add(next);
            // L'autre héros vient juste après : son tour s'ouvre en même temps.
            while (next.Ai is null && _currentIndex + 1 < _combatants.Count && _combatants[_currentIndex + 1] is { Ai: null } other && other.Team == next.Team)
            {
                _currentIndex++;
                if (other.IsActive && BeginTurn(other))
                {
                    _open.Add(other);
                }
            }

            return;
        }
    }

    /// <summary>Début de tour. Renvoie <c>false</c> si le combattant ne joue finalement pas (fuite réussie, mort).</summary>
    private bool BeginTurn(Combatant combatant)
    {
        // Personne ne l'a touché depuis sa déclaration de fuite : il quitte le combat.
        if (combatant.IsFleeing && !_exitCells.Contains(combatant.Position))
        {
            // Il a quitté la sortie de lui-même (une esquive, une charge) : plus rien par où partir.
            combatant.IsFleeing = false;
            Events.Publish(new FleeFailedEvent(combatant));
        }

        if (combatant.IsFleeing)
        {
            combatant.IsFleeing = false;
            combatant.HasFled = true;
            Events.Publish(new CombatantFledEvent(combatant));
            TrackGoal(combatant);
            UpdateOutcome();
            return false;
        }

        combatant.Block = Math.Max(Round <= 1 ? combatant.Perks.Guard : 0, combatant.Perks.Has(HeroPower.Bulwark) ? combatant.Block / 3 : 0);
        combatant.Brace = combatant.Brace is { Lasts: true } patient ? patient : null;
        combatant.Riposte = null;
        combatant.StepsLeft = combatant.Pace + combatant.Perks.FreeSteps;
        combatant.MovesThisTurn = 0;
        combatant.TurnSteps = 0;
        combatant.HasAttacked = false;
        combatant.AttacksMade = 0;
        combatant.HasPlayed = false;
        combatant.HasPressed = false;
        combatant.HasParried = false;
        combatant.OnGuard = false;
        combatant.GaveItselfAway = false;
        Events.Publish(new TurnStartedEvent(combatant, Round));
        Lead(combatant);

        ResolvePreparedStrike(combatant);
        StrikeWhoeverStayed(combatant);
        ApplyStatusDamage(combatant);
        if (Burns(combatant, combatant.Position))
        {
            Harm(combatant, TerrainHarm.Fire, FireDamage(combatant));
        }

        if (IsOver || !combatant.IsActive)
        {
            return false;
        }

        // Le pacte prend toujours son dû, mais jamais la dernière goutte.
        Harm(combatant, TerrainHarm.Pact, Math.Min(combatant.Perks.Pact, combatant.Hp - 1));
        Chant(combatant);
        PlayMaster(combatant);
        if (IsOver || !combatant.IsActive)
        {
            return false;
        }

        combatant.Cards.RefillHand(Rules.HandSize, _random);
        // L'arme du dos reste prête : en la sortant, on ne découvre rien que l'aperçu n'ait montré.
        combatant.Reserve?.Cards.RefillHand(Rules.HandSize, _random);
        combatant.DecisionPoints = ExpectedDecisionPoints(combatant);
        combatant.CarriedDecisionPoints = 0;
        combatant.LostDecisionPoints = 0;
        return true;
    }

    private void ResolvePreparedStrike(Combatant combatant)
    {
        if (combatant.Prepared is not { } strike)
        {
            return;
        }

        combatant.Prepared = null;
        bool hit = strike.Target.IsActive && CanTargetFrom(strike.Card, combatant.Position, strike.Target);
        combatant.Whiffs = hit ? 0 : combatant.Whiffs + (strike.Target.IsActive ? 1 : 0);
        Events.Publish(new PreparedStrikeResolvedEvent(combatant, strike.Target, strike.Card, hit));
        if (hit)
        {
            // Le coup de grâce éventuel revient à la carte qui a préparé le coup.
            _activeUse = strike.Use;
            DealDamage(combatant, strike.Target, strike.Amount, card: strike.Card);
            _activeUse = null;
        }
    }

    /// <summary>
    /// L'arme est levée depuis tout un tour et quelqu'un est resté au contact sans rien faire : elle tombe avant qu'on reprenne
    /// la main (demandé par l'auteur le 31/12/2026). Plusieurs ennemis : le premier dans le sens des aiguilles d'une montre.
    /// </summary>
    private void StrikeWhoeverStayed(Combatant combatant)
    {
        if (!IsOver && combatant is { IsActive: true, Brace: { Lasts: true } } && WaitingPrey(combatant) is { } prey)
        {
            Release(combatant, prey);
        }
    }

    /// <summary>Celui que le coup en attente prendrait au début du prochain tour, si personne ne bouge.</summary>
    public Combatant? WaitingPrey(Combatant waiting) => waiting.Brace is not { Lasts: true } brace ? null
        : EnemiesOf(waiting).Where(e => e.Position.DistanceTo(waiting.Position) <= brace.Reach && HexPathfinder.HasLineOfSight(Arena, waiting.Position, e.Position))
            .OrderBy(e => e.Position.DistanceTo(waiting.Position)).ThenBy(e => waiting.Position.ClockTo(e.Position)).FirstOrDefault();

    private void ApplyStatusDamage(Combatant combatant)
    {
        foreach (CardInstance card in combatant.Cards.Hand.ToList())
        {
            int damage = card.Definition.InHandDamagePerTurn;
            if (damage <= 0 || !combatant.IsAlive)
            {
                continue;
            }

            combatant.Hp = LifeAfter(combatant, damage);
            Events.Publish(new StatusDamageEvent(combatant, card.Definition, damage));
            if (!combatant.IsAlive)
            {
                Kill(combatant);
            }
        }
    }

    private void Kill(Combatant combatant)
    {
        if (_activeUse is not null && _activeUse.Source != combatant)
        {
            _activeUse.Killed = true;
            if (_activeUse.Source is { Perks.Chase: > 0 } runner && runner.Team != combatant.Team && IsTurnOf(runner))
            {
                runner.StepsLeft += runner.Perks.Chase;
            }

            if (_activeUse.Source is { TookHeart: false, Perks.KillPoints: > 0 } slayer && _activeUse.Source.Team != combatant.Team && IsTurnOf(slayer))
            {
                slayer.TookHeart = true;
                slayer.DecisionPoints += slayer.Perks.KillPoints;
            }

            if (_activeUse.Source is { IsActive: true } fed && fed.Team != combatant.Team && fed.Perks.Has(HeroPower.Feast))
            {
                Heal(fed, HeroPowers.FeastHeal);
            }
        }

        combatant.Prepared = null;
        combatant.Brace = null;
        combatant.IsFleeing = false;
        combatant.FellToOthers = Current is { } killer && killer.Team != combatant.Team && killer.Team != Team.Players;
        Events.Publish(new CombatantDiedEvent(combatant));
        TrackGoal(combatant);
        DropFinds(combatant);

        // Moral dynamique (§7.9) : ses alliés vacillent (beaucoup plus si c'était le chef),
        // ses adversaires reprennent courage.
        foreach (Combatant other in _combatants.Where(c => c.IsActive).ToList())
        {
            ShiftMorale(other, other.Team == combatant.Team
                ? -(combatant.IsLeader ? Rules.LeaderFallenMorale : Rules.AllyFallenMorale)
                : Rules.KillMorale);
        }

        UpdateOutcome();
    }

    private void ShiftMorale(Combatant combatant, float amount)
    {
        combatant.MoraleShift += amount;
        Events.Publish(new MoraleChangedEvent(combatant, amount, MoraleOf(combatant)));
    }

    private void UpdateOutcome()
    {
        if (IsOver)
        {
            return;
        }

        List<Team> activeTeams = _combatants.Where(c => c.IsActive).Select(c => c.Team).Distinct().ToList();

        // Combat sans joueur (aventuriers contre monstres, monstres entre eux) : il s'arrête quand
        // un seul camp reste sur le terrain. L'issue est alors une « victoire » neutre ; c'est
        // WinningTeam qui dit qui l'emporte.
        if (!_combatants.Any(c => c.Team == Team.Players))
        {
            if (activeTeams.Count > 1)
            {
                return;
            }

            WinningTeam = activeTeams.Count == 1 ? activeTeams[0] : null;
            Outcome = CombatOutcome.Victory;
            Events.Publish(new CombatEndedEvent(Outcome));
            return;
        }

        // Avec des alliés (aventuriers PNJ, §10), c'est le joueur qui compte : s'il tombe ou fuit,
        // le combat est perdu ou fui, même si ses alliés tiennent encore.
        List<Combatant> humans = _combatants.Where(c => c.Team == Team.Players && c.Ai is null).ToList();
        bool playersLeft = humans.Count > 0 ? humans.Any(c => c.IsActive) : activeTeams.Contains(Team.Players);
        bool monstersLeft = activeTeams.Any(t => t != Team.Players) || MoreToCome;

        if (!playersLeft)
        {
            Outcome = (humans.Count > 0 ? humans : _combatants.Where(c => c.Team == Team.Players)).Any(c => c.HasFled) ? CombatOutcome.Fled : CombatOutcome.Defeat;
            WinningTeam = activeTeams.Count == 1 ? activeTeams[0] : null;
        }
        else if (!monstersLeft)
        {
            Outcome = CombatOutcome.Victory;
            WinningTeam = Team.Players;
        }
        else
        {
            return;
        }

        SettleGoal(Outcome == CombatOutcome.Victory ? FightGoalState.Reached : FightGoalState.Missed);
        Events.Publish(new CombatEndedEvent(Outcome));
    }
}
