using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Isekai.Core;
using Isekai.Presentation.World;
using Isekai.Simulation.AI;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Network;

namespace Isekai.Presentation.Combat;

/// <summary>Ce qui relie les deux écrans d'un même combat.</summary>
public sealed class FightLink
{
    /// <summary>Cet ordinateur mène le combat : il joue les monstres et décide de l'ordre des gestes. L'autre suit.</summary>
    public required bool Drives { get; init; }

    /// <summary>Identifiant du héros qui se joue ici.</summary>
    public required int HeroId { get; init; }

    /// <summary>Le héros de l'autre joueur, s'il se bat aussi.</summary>
    public Combatant? Other { get; init; }

    /// <summary>Cases de départ que l'autre peut choisir.</summary>
    public IReadOnlyCollection<HexCoord> OtherStarts { get; init; } = Array.Empty<HexCoord>();

    /// <summary>Comment le jeu joue l'autre héros si son joueur s'en va.</summary>
    public AiProfile OtherProfile { get; init; } = new();

    public required Action<NetMessage> Send { get; init; }

    /// <summary>Chez celui qui suit : donne un corps au renfort qui arrive.</summary>
    public Func<FighterSheet, Combatant?>? Welcome { get; init; }
}

/// <summary>
/// Un combat à deux joueurs (§12). Les deux composent leur tour en même temps, chacun voit ce que l'autre prévoit, puis les
/// deux files se jouent en alternance.
/// </summary>
/// <remarks>
/// Un seul ordinateur mène (<see cref="FightLink.Drives"/>) : il envoie chaque geste accompli, dans l'ordre, et l'autre les
/// refait sur sa propre copie du combat (<see cref="CombatSession.Apply"/>). Celui qui suit ne change donc jamais rien de
/// lui-même : il envoie ses choix (case, file, parade, enchaînement) et attend de les voir revenir.
/// </remarks>
public partial class CombatController
{
    /// <summary>Temps (s) laissé à l'autre pour répondre à une attaque ou à un enchaînement : ses animations peuvent être en retard.</summary>
    private const double ReplySeconds = 25;

    /// <summary>Au-delà de son sablier, temps (s) avant de considérer que l'autre ne répond plus.</summary>
    private const double SilenceSeconds = 90;

    private static readonly Color OtherPathColor = new(1f, 0.79f, 0.36f, 0.42f);
    private static readonly Color OtherGhostColor = new(1f, 0.66f, 0.2f, 0.55f);

    private readonly Queue<NetMessage> _inbox = new();
    private CombatStep? _reply;
    private FightPlanMessage? _otherPlan;
    private TurnPlanner? _otherPreview;
    private UnitView? _otherGhost;
    private string _otherText = string.Empty;
    private string _clash = string.Empty;
    private bool _started;
    private bool _ready;
    private bool _otherReady;
    private bool _otherGone;
    private bool _left;
    private int _submittedRound = -1;

    /// <summary>Lien avec l'autre écran (<c>null</c> : combat en solo). À donner avant <see cref="Begin"/>.</summary>
    public FightLink? Link { get; set; }

    /// <summary>Cet écran a cessé de suivre le combat, qui continue chez l'autre.</summary>
    public bool Abandoned => _left;

    private bool Follows => Link is { Drives: false };

    /// <summary>L'autre joueur, tant qu'il joue lui-même.</summary>
    private Combatant? Partner => Link?.Other is { Ai: null } other ? other : null;

    /// <summary>Un message de l'autre écran au sujet de ce combat.</summary>
    public void Receive(NetMessage message)
    {
        switch (message)
        {
            case FightLeaveMessage when Follows:
                Abandon();
                break;
            case FightLeaveMessage:
                OtherLeft();
                break;
            case FightReadyMessage:
                _otherReady = true;
                if (_preparing && _ready)
                {
                    FinishPreparation(force: true);
                }
                else if (_preparing)
                {
                    RefreshPreparationUi();
                }

                break;
            case FightPlanMessage plan:
                _otherPlan = plan;
                RefreshOther();
                break;
            case FightAskMessage { Step: var step } when !Follows:
                Answer(step);
                break;
            case FightStepMessage or FightJoinMessage when Follows && !_started:
                FollowPreparation(message);
                break;
            case FightStepMessage or FightThreatMessage when Follows:
                _inbox.Enqueue(message);
                break;
        }
    }

    /// <summary>L'autre joueur est parti : le jeu finira le combat à la place de son héros.</summary>
    public void OtherLeft()
    {
        _otherGone = true;
        _otherReady = true;
        if (_preparing && _ready)
        {
            FinishPreparation(force: true);
        }
    }

    private void SetUpLink()
    {
        if (Link is { Drives: true } link)
        {
            _session.Acted += step => link.Send(new FightStepMessage(step, _session.Digest()));
        }
    }

    // ───────────────────────────── Préparation ─────────────────────────────

    /// <summary>La préparation est encore ouverte (sondes).</summary>
    public bool Preparing => _preparing;

    /// <summary>Choisit une autre case de départ, comme d'un clic (sondes). Renvoie la case demandée.</summary>
    public HexCoord? PickAnotherStart()
    {
        HexCoord? cell = _startChoices.Where(c => _session.Combatants.All(o => o.Position != c)).Cast<HexCoord?>().FirstOrDefault();
        if (cell is { } wanted)
        {
            OnPreparationClick(wanted);
        }

        return cell;
    }

    /// <summary>Le bouton PRÊT (sondes).</summary>
    public void PressReady() => FinishPreparation();

    /// <summary>Celui qui suit voit la préparation se dérouler, et le combat commencer.</summary>
    private void FollowPreparation(NetMessage message)
    {
        if (message is FightJoinMessage join)
        {
            if (Link!.Welcome!(join.Fighter) is not { } newcomer || _session.ById(join.After) is not { } after || !_session.TryJoinBeforeStart(newcomer, after))
            {
                Desync($"renfort {join.Fighter.Name}");
                return;
            }

            _views[newcomer].SnapTo(_grid.CellToWorld(newcomer.Position));
            FaceEnemies();
            RefreshLabels();
            return;
        }

        var (step, digest) = (FightStepMessage)message;
        if (!_session.Apply(step) || _session.Digest() != digest)
        {
            Desync(step.ToString());
            return;
        }

        if (step is PlaceStep place)
        {
            ShowPlace(_session.ById(place.Actor)!);
        }
        else if (step is StartStep)
        {
            _started = true;
            LeavePreparation();
            _hud.Flash("COMBAT", "Un ennemi te barre la route.");
            Pump();
        }
    }

    private void ShowPlace(Combatant combatant)
    {
        _views[combatant].SnapTo(_grid.CellToWorld(combatant.Position));
        FaceEnemies();
        if (_preparing)
        {
            RefreshPreparationUi();
        }
    }

    /// <summary>Ce que l'autre joueur vient de décider, chez celui qui mène.</summary>
    private void Answer(CombatStep step)
    {
        if (Partner is not { } other || step.Actor != other.Id)
        {
            return;
        }

        switch (step)
        {
            case PlaceStep place when _preparing && Link!.OtherStarts.Contains(new HexCoord(place.Q, place.R)):
                if (_session.TryPlaceBeforeStart(other, new HexCoord(place.Q, place.R)))
                {
                    ShowPlace(other);
                }

                break;
            case OrderStep order when _session.CanAct(other):
                if (_session.TryGiveOrder(other, order.Order, _session.ById(order.Target)))
                {
                    SayOrder(other, order.Order, _session.ById(order.Target));
                }

                break;
            case MoveStep move when _session.CanAct(other):
                if (_session.TryMove(other, new HexCoord(move.Q, move.R)) && _awaitingPlayer)
                {
                    ShowWalk();
                }

                break;
            case DefenseStep or ComboStep:
                _reply = step;
                break;
        }
    }

    // ───────────────────────────── Celui qui suit ─────────────────────────────

    /// <summary>Un pas de la boucle chez celui qui suit. <c>false</c> : la boucle s'arrête (à lui de jouer, ou il a quitté).</summary>
    private async Task<bool> Follow()
    {
        if (_session.CanAct(_hero) && _submittedRound != _session.Round)
        {
            if (!_autoplay)
            {
                StartHourglass();
                EnterPlayerInput();
                return false;
            }

            var plan = new TurnPlanner(_session, _hero);
            ComposeDemoPlan(plan);
            Submit(plan);
        }

        WaitingHint();
        while (_inbox.Count == 0)
        {
            await NextFrame();
            if (_left)
            {
                return true;
            }
        }

        switch (_inbox.Dequeue())
        {
            case FightThreatMessage { Blow: var blow }:
                DefenseOutcome outcome = DefenseOutcome.Missed;
                if (_session.ById(blow.Actor) is { } attacker && CombatSession.CardOf(attacker, blow) is { } card && (!_autoplay || DemoReaction(Defense).Active))
                {
                    outcome = await RunDefense(attacker, card.Definition);
                }

                Link!.Send(new FightAskMessage(new DefenseStep(_hero.Id, outcome)));
                break;
            case FightStepMessage { Step: var step, Digest: var digest }:
                if (!_session.Apply(step) || _session.Digest() != digest)
                {
                    Desync(step.ToString());
                    return true;
                }

                if (step is OrderStep order)
                {
                    SayOrder(_session.ById(order.Actor)!, order.Order, _session.ById(order.Target));
                }

                if (step is CardStep && step.Actor == _hero.Id && _hero.PendingCombo is { } pending)
                {
                    await PlayPendingEvents();
                    RefreshLabels();
                    Link!.Send(new FightAskMessage(new ComboStep(_hero.Id, _autoplay ? ComboOutcome.Hit : await RunCombo(pending))));
                }

                break;
        }

        return true;
    }

    /// <summary>Pendant qu'on compose, l'autre peut donner une consigne ou marcher : cela se voit tout de suite.</summary>
    private void TakeStepsWhilePlanning()
    {
        while (Follows && _awaitingPlayer && _inbox.TryPeek(out NetMessage? next) && next is FightStepMessage { Step: OrderStep or MoveStep } taken)
        {
            _inbox.Dequeue();
            if (!_session.Apply(taken.Step) || _session.Digest() != taken.Digest)
            {
                Desync(taken.Step.ToString());
                return;
            }

            if (taken.Step is OrderStep order)
            {
                SayOrder(_session.ById(order.Actor)!, order.Order, _session.ById(order.Target));
                RefreshPlayerUi();
                continue;
            }

            _walkAskedUntil = taken.Step.Actor == _hero.Id ? 0 : _walkAskedUntil;
            ShowWalk();
        }
    }

    /// <summary>Les deux écrans ne racontent plus la même chose : mieux vaut s'arrêter que de jouer un combat faux.</summary>
    private void Desync(string where)
    {
        Log.Error(LogCategory, $"Les deux écrans ont divergé ({where}) : cet écran quitte le combat.");
        Link!.Send(new FightLeaveMessage());
        Abandon();
    }

    /// <summary>Quitte ce combat sans attendre sa fin : il continue chez l'autre.</summary>
    public void Abandon()
    {
        if (_left)
        {
            return;
        }

        _left = true;
        if (!_pumping)
        {
            Close();
        }
    }

    // ───────────────────────────── Celui qui mène ─────────────────────────────

    /// <summary>Le tour des deux héros, une fois celui d'ici composé : on attend l'autre, puis tout se joue en alternance.</summary>
    private async Task PlayTogether()
    {
        var plans = new List<TurnPlanner>();
        if (_session.CanAct(_hero))
        {
            TurnPlanner mine = _submitted ?? new TurnPlanner(_session, _hero);
            if (_autoplay)
            {
                ComposeDemoPlan(mine);
            }

            plans.Add(mine);
        }

        _submitted = null;
        if (Partner is { } other && _session.CanAct(other))
        {
            WaitingHint();
            double deadline = _session.Rules.MaxTurnSeconds + SilenceSeconds;
            if (await Until(() => _otherPlan is { Ready: true } plan && plan.Round == _session.Round, deadline))
            {
                plans.Add(TurnPlanner.FromSteps(_session, other, _otherPlan!.Steps));
            }
            else if (!_left)
            {
                DropPartner(other);
            }
        }

        HideOther();
        _hud.SetHint(string.Empty);
        for (bool more = true; more && !_session.IsOver && !_left;)
        {
            more = false;
            foreach (TurnPlanner plan in plans)
            {
                // Avant de jouer, pas après : l'autre peut répondre à l'enchaînement pendant que l'animation tourne encore ici.
                _reply = null;
                if (!plan.ExecuteNext(skipRefused: true))
                {
                    continue;
                }

                more = true;
                await PlayPendingEvents();
                RefreshLabels();
                if (plan.Actor.PendingCombo is { } pending)
                {
                    _session.ResolveCombo(plan.Actor, plan.Actor == _hero ? await RunCombo(pending) : await AskCombo(plan.Actor));
                    await PlayPendingEvents();
                    RefreshLabels();
                }
            }
        }

        Log.Info(LogCategory, $"Tour à deux joué : {string.Join(", ", plans.Select(p => $"{p.Actor.Name} {p.Played}/{p.Actions.Count}"))}.");
        plans.ForEach(p => p.Finish());
    }

    private void DropPartner(Combatant other)
    {
        Log.Info(LogCategory, $"{other.Name} : le jeu finit le combat à sa place.");
        if (!_otherGone)
        {
            Link!.Send(new FightLeaveMessage());
            _otherGone = true;
        }

        _session.HandOver(other, Link!.OtherProfile);
    }

    private async Task<ComboOutcome> AskCombo(Combatant other)
    {
        return await Until(() => _reply is ComboStep, ReplySeconds) ? ((ComboStep)_reply!).Outcome : ComboOutcome.Missed;
    }

    /// <summary>L'ennemi frappe l'autre héros : c'est à son joueur de parer.</summary>
    private async Task<DefenseOutcome> AskDefense(Combatant attacker, CombatDecision decision, Combatant other)
    {
        if (_otherGone)
        {
            return DefenseOutcome.Missed;
        }

        _reply = null;
        Link!.Send(new FightThreatMessage(CombatSession.StepOf(attacker, decision.Card!, other)));
        return await Until(() => _reply is DefenseStep, ReplySeconds) ? ((DefenseStep)_reply!).Outcome : DefenseOutcome.Missed;
    }

    /// <summary>Attend une réponse de l'autre. <c>false</c> : il est parti, ou n'a rien dit à temps.</summary>
    private async Task<bool> Until(Func<bool> answered, double seconds)
    {
        // En temps réel : les ralentis et l'accélération d'ici ne changent rien pour lui.
        ulong limit = Time.GetTicksMsec() + (ulong)(seconds * 1000);
        while (!answered() && !_otherGone && !_left && Time.GetTicksMsec() < limit)
        {
            if (_pending.Count > 0)
            {
                // Il marche pendant qu'on l'attend.
                await PlayPendingEvents();
            }

            await NextFrame();
        }

        return answered();
    }

    public override void _ExitTree()
    {
        // Partie coupée en plein ralenti : le menu, lui, tourne à vitesse normale.
        if (IsInstanceValid(_hud) && _baseTimeScale > 0)
        {
            Engine.TimeScale = _baseTimeScale;
        }
    }

    private async Task NextFrame() => await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

    // ───────────────────────────── Ce que l'autre prévoit ─────────────────────────────

    /// <summary>La file validée ici, en attente de celle de l'autre.</summary>
    private TurnPlanner? _submitted;

    private void Submit(TurnPlanner plan)
    {
        _submittedRound = _session.Round;
        _submitted = plan;
        _clock.EndTurn();
        _hud.SetTimer(null);
        SendPlan(plan, ready: true);
    }

    private void SendPlan(TurnPlanner plan, bool ready)
    {
        if (Follows || Partner is not null)
        {
            Link!.Send(new FightPlanMessage(_session.Round, plan.ToSteps(), ready));
        }
    }

    private void WaitingHint()
    {
        if (Partner is { IsActive: true } other && _session.CanAct(other))
        {
            _hud.SetHint(_otherPlan is { Ready: true } plan && plan.Round == _session.Round ? string.Empty : $"{_otherText}En attente de {other.Name}…");
        }
    }

    /// <summary>Montre la file de l'autre : ses gestes au-dessus des nôtres, son fantôme là où il finira.</summary>
    private void RefreshOther()
    {
        if (Partner is not { } other || _otherPlan is not { } plan || plan.Round != _session.Round || !_session.CanAct(other) || _session.IsOver || (_pumping && _submittedRound != _session.Round))
        {
            return;
        }

        _otherPreview = TurnPlanner.FromSteps(_session, other, plan.Steps);
        IEnumerable<string> words = _otherPreview.Actions.Select(a => a switch
        {
            PlannedMove => "marche",
            PlannedTopple => "renverse un rocher",
            PlannedCard card => card.Card.Definition.Name + (card.Target is { } target ? $" sur {target.Name}" : string.Empty),
            _ => "fuite",
        });
        string does = !_otherPreview.IsEmpty ? string.Join(" › ", words) : plan.Ready ? "ne fait rien" : "réfléchit…";
        _otherText = $"{other.Name.ToUpperInvariant()}{(plan.Ready ? " (prêt)" : string.Empty)} : {does}\n";
        if (_otherGhost is null)
        {
            _otherGhost = UnitView.Create(_views[other].Visual, "OtherGhost");
            _views[other].GetParent().AddChild(_otherGhost);
            _otherGhost.MakeGhost(OtherGhostColor);
        }

        _otherGhost.Visible = _otherPreview.Ghost.Position != other.Position;
        if (_otherGhost.Visible)
        {
            _otherGhost.SnapTo(_grid.CellToWorld(_otherPreview.Ghost.Position));
            if (_session.EnemiesOf(other).OrderBy(e => e.Position.DistanceTo(_otherPreview.Ghost.Position)).FirstOrDefault() is { } foe)
            {
                _otherGhost.FaceTowards(_grid.CellToWorld(foe.Position));
            }
        }

        if (_awaitingPlayer)
        {
            FindClash();
            RefreshPlayerUi();
        }
        else
        {
            WaitingHint();
        }
    }

    /// <summary>Les deux files se gênent-elles ? Répétition exacte de ce qui va se jouer.</summary>
    private void FindClash()
    {
        _clash = string.Empty;
        if (_plan is null || _otherPreview is null || _otherPlan?.Round != _session.Round)
        {
            return;
        }

        // Celui qui mène joue toujours le premier.
        bool first = Link!.Drives;
        PlannedAction? clash = DuoTurn.Clashes(_session, first ? _plan : _otherPreview, first ? _otherPreview : _plan).FirstOrDefault();
        if (clash is not null)
        {
            bool mine = _plan.Actions.Contains(clash);
            string what = clash is PlannedCard card ? card.Card.Definition.Name : "déplacement";
            _clash = $"\nVous vous gênez : {(mine ? "ton" : "son")} action « {what} » ne pourra pas se jouer.";
        }
    }

    private IEnumerable<(HexCoord, Color)> OtherHints()
        => _otherPreview is null || _otherPlan?.Round != _session.Round
            ? Enumerable.Empty<(HexCoord, Color)>()
            : _otherPreview.Actions.OfType<PlannedMove>().SelectMany(m => m.Path).Select(c => (c, OtherPathColor));

    private void HideOther()
    {
        _otherPreview = null;
        _otherText = string.Empty;
        _clash = string.Empty;
        if (_otherGhost is not null)
        {
            _otherGhost.Visible = false;
        }
    }
}
