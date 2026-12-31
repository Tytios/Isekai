using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Presentation.UI;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Progression;

namespace Isekai.Presentation.Combat;

/// <summary>Le premier combat, guidé par Hilda : elle dit le geste, une flèche montre où, et rien ne presse (<see cref="FightLesson"/>).</summary>
public partial class CombatController
{
    private LessonGuide? _guide;
    private bool _placed;

    /// <summary>L'anneau à l'écran est celui d'un coup reçu, et non du sien.</summary>
    private bool _parrying;

    /// <summary>Quand l'anneau en cours touchera le cercle (s).</summary>
    private double _ringLead;

    /// <summary>Option de développement « --lesson=Strike » : la leçon se joue seule et s'arrête à ce geste.</summary>
    public static LessonStep? LessonStop { get; } = System.Array.Find(OS.GetCmdlineUserArgs(), a => a.StartsWith("--lesson=", System.StringComparison.Ordinal)) is { } wanted
        && System.Enum.TryParse(wanted["--lesson=".Length..], out LessonStep stop) ? stop : null;

    /// <summary>La leçon en cours ; <c>null</c> : un combat ordinaire.</summary>
    public FightLesson? Lesson { get; set; }

    /// <summary>Le visage de celle qui parle.</summary>
    public Texture2D? LessonVoice { get; set; }

    /// <summary>Ce que montre la leçon en ce moment (sondes).</summary>
    public LessonGuide? Guide => _guide;

    private Combatant? LessonFoe => KnownFoes(View, Shown).FirstOrDefault(e => e.IsActive);

    /// <summary>Une case d'où l'on est plus près du mannequin qu'ici, la plus proche de lui.</summary>
    public HexCoord? LessonCell()
    {
        if (_preparing)
        {
            return _startChoices.Where(c => c != _hero.Position).OrderBy(c => LessonFoe is { } dummy ? c.DistanceTo(dummy.Position) : 0).Cast<HexCoord?>().FirstOrDefault();
        }

        if (_plan is not { } plan || LessonFoe is not { } foe)
        {
            return null;
        }

        int now = plan.Ghost.Position.DistanceTo(foe.Position);
        return View.ReachableCells(plan.Ghost).Where(c => c.Key.DistanceTo(foe.Position) < now)
            .OrderBy(c => c.Key.DistanceTo(foe.Position)).ThenBy(c => c.Value).Select(c => (HexCoord?)c.Key).FirstOrDefault();
    }

    /// <summary>Une attaque jouable tout de suite sur le mannequin.</summary>
    public CardInstance? LessonCard()
        => _plan is not { } plan ? null : plan.Ghost.Cards.Hand.FirstOrDefault(c => c.Definition.Kind == CardKind.Attack && c.Definition.Targeting != CardTargeting.Self && View.CanPlay(plan.Ghost, c) && TargetsOf(c).Any());

    /// <summary>De quoi se mettre en garde, si on ne l'est pas encore.</summary>
    public CardInstance? LessonGuard()
        => _plan is not { } plan || plan.Ghost.OnGuard ? null : plan.Ghost.Cards.Playable.FirstOrDefault(c => c.Definition.IsGuard && View.CanPlay(plan.Ghost, c));

    private void TickLesson()
    {
        if (Lesson is not { } lesson)
        {
            return;
        }

        if (_guide is null)
        {
            _guide = new LessonGuide { Name = "Guide", Portrait = LessonVoice };
            _hud.AddChild(_guide);
        }

        // Une seule voix à la fois.
        _hud.SetHint(string.Empty);
        _guide.Visible = !DeckOpen && !GetTree().Paused;
        if (_session.IsOver)
        {
            _guide.Hush();
            return;
        }

        HexCoord? cell = LessonCell();
        CardInstance? card = _awaitingPlayer ? LessonCard() : null;
        CardInstance? guard = _awaitingPlayer ? LessonGuard() : null;
        LessonStep before = lesson.Step;
        LessonStep step = lesson.Observe(new LessonView(_preparing, _placed, _awaitingPlayer, LessonFoe is { } foe && foe.Position.DistanceTo(Shown.Position) <= 1, cell is not null,
            Queued.OfType<PlannedCard>().Any(c => c.Card.Definition.Kind == CardKind.Attack), card is not null, _defenseActive && _parrying, _defenseActive && !_parrying, guard is not null));
        if (step != before)
        {
            Log.Info(LogCategory, $"Leçon : {step}.");
        }

        string next = InputActions.KeyOf(InputActions.EndTurn);
        switch (step)
        {
            case LessonStep.Place:
                _guide.Say("Choisis ta case de départ, en bleu. Prends ton temps : lui n'a rien de prévu.", AtCell(cell));
                break;
            case LessonStep.Ready:
                _guide.Say($"Bien. Quand tu es en place, appuie sur PRÊT ou [{next}].", frame: _hud.EndTurnFrame);
                break;
            case LessonStep.Walk:
                _guide.Say("Clique une case à côté de lui pour t'approcher. Il ne reculera pas, il est cloué.", AtCell(cell));
                break;
            case LessonStep.Strike when _selected is null:
                _guide.Say(lesson.Tries > 0 ? "Raté, et alors ? On recommence : frappe, mets-toi en garde, puis pare." : "Choisis une carte d'attaque. Chacune coûte des points de décision, les PD.", frame: card is null ? null : _hud.CardFrame(card));
                break;
            case LessonStep.Strike:
                _guide.Say("Et maintenant, clique le mannequin. Vise la paille.", LessonFoe is { } target ? _camera.UnprojectPosition(_grid.CellToWorld(target.Position) + (Vector3.Up * 1.9f)) : null);
                break;
            case LessonStep.Guard:
                _guide.Say("Garde des PD pour ta garde : clique cette carte. Sans elle, tu encaisses les bras ballants.", frame: guard is null ? null : _hud.CardFrame(guard));
                break;
            case LessonStep.Validate:
                _guide.Say($"Ton tour est prévu, pas encore joué. Valide ton tour avec [{next}].", frame: _hud.EndTurnFrame);
                break;
            case LessonStep.Watch:
                _guide.Say("Regarde. Tu joues, puis il joue : chacun son tour.");
                break;
            case LessonStep.Press:
                _guide.Say($"Une ouverture ! [{InputActions.KeyOf(InputActions.React)}] quand l'anneau touche le cercle, et ton coup porte plus fort.");
                break;
            case LessonStep.Parry:
                _guide.Say($"Il frappe, et tu es en garde ! Appuie sur [{InputActions.KeyOf(InputActions.React)}] quand l'anneau touche le cercle.");
                break;
            default:
                _guide.Say(lesson.Parried ? "Belle parade ! Il est découvert : ton prochain coup peut porter plus fort. Finis-le." : "La parade viendra. Tu sais le reste : finis-le.");
                break;
        }

        if (LessonStop is { } stop && step != stop)
        {
            DoLesson();
        }
    }

    /// <summary>« Valider » reste sans effet tant que le geste n'est pas fait (sondes).</summary>
    public bool LessonRefuses()
    {
        (bool preparing, bool awaiting) = (_preparing, _awaitingPlayer);
        OnEndTurnPressed();
        return (preparing, awaiting) == (_preparing, _awaitingPlayer);
    }

    /// <summary>Fait le geste demandé, et rien d'autre (sondes).</summary>
    public void DoLesson()
    {
        switch (Lesson?.Step)
        {
            case LessonStep.Place when LessonCell() is { } start:
                OnPreparationClick(start);
                break;
            case LessonStep.Walk when LessonCell() is { } near:
                OnCellClicked(near);
                break;
            case LessonStep.Strike when _selected is not null && LessonFoe is { } foe:
                OnCellClicked(foe.Position);
                break;
            case LessonStep.Strike when LessonCard() is { } card:
                OnCardPressed(card);
                break;
            case LessonStep.Press or LessonStep.Parry when _defensePress is null && _defenseElapsed >= _ringLead - 0.03:
                Input.ParseInputEvent(new InputEventAction { Action = InputActions.React, Pressed = true });
                break;
            case LessonStep.Guard when LessonGuard() is { } guard:
                OnCardPressed(guard);
                break;
            case LessonStep.Finish:
                _autoplay = true;
                OnEndTurnPressed();
                break;
            case LessonStep.Ready or LessonStep.Validate:
                OnEndTurnPressed();
                break;
        }
    }

    private Vector2? AtCell(HexCoord? cell) => cell is { } at ? _camera.UnprojectPosition(_grid.CellToWorld(at) + (Vector3.Up * 0.2f)) : null;

    /// <summary>Le geste demandé n'est pas encore fait : « valider » ne répond pas.</summary>
    private bool LessonHolds()
    {
        if (Lesson is not { CanGoOn: false })
        {
            return false;
        }

        Game.Instance.Audio.PlayUi(UiSound.Error);
        return true;
    }

    /// <summary>La même parade, au ralenti.</summary>
    private DefenseTuning Taught(DefenseTuning timing)
        => Lesson is null ? timing : timing.Eased(FightLesson.Ease) with { LeadTime = timing.LeadTime * FightLesson.Slowness, HeraldTime = 1.8 };
}
