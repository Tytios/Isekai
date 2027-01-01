using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Core;
using Isekai.Presentation.UI;
using Isekai.Presentation.World;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Hex;

namespace Isekai.Presentation.Combat;

/// <summary>
/// Réflexion pendant la composition du tour : changer l'ordre de la file (§7.10), et relire son deck et ses
/// enchaînements (§7.12) sans quitter le combat.
/// </summary>
public partial class CombatController
{
    private const ulong RefusalMs = 4000;
    private FightDeckMenu? _deckMenu;
    private string _refusal = string.Empty;
    private ulong _refusalUntil;

    /// <summary>Enchaînements des armes du héros, prêts ou non, tels que le deck les montre.</summary>
    /// <remarks>Vrai : ceux de l'arme qu'il avait dans le dos au début du combat.</remarks>
    public Func<bool, IReadOnlyList<ComboLine>> ComboLines { get; set; } = _ => Array.Empty<ComboLine>();

    /// <summary>Montre sur le personnage l'arme qu'il vient de sortir (fourni par le monde).</summary>
    public Action<UnitView, Combatant>? ShowWeapon { get; set; }

    /// <summary>La file en cours (sondes).</summary>
    public IReadOnlyList<PlannedAction> Queued => _plan?.Actions ?? Array.Empty<PlannedAction>();

    /// <summary>Le joueur a-t-il la main ? (sondes)</summary>
    public bool IsComposing => _awaitingPlayer && _plan is not null;

    /// <summary>Vide la file (sondes).</summary>
    public void ClearQueue()
    {
        _plan?.Clear();
        RefreshPlan();
    }

    /// <summary>
    /// Compose un tour qu'on peut jouer dans tous les sens (un pas, une parade, ou deux pas voisins), et renvoie sa copie
    /// pour essayer d'autres ordres à part (sondes).
    /// </summary>
    public TurnPlanner? ComposeTrial()
    {
        if (_plan is null)
        {
            return null;
        }

        _plan.Clear();
        List<HexCoord> steps = _plan.Projected.ReachableCells(_plan.Ghost).Where(c => c.Value == 1).Select(c => c.Key).ToList();
        if (steps.Count > 0)
        {
            _plan.TryAddMove(steps[0]);
        }

        // La main est tirée au sort : la première carte sur soi peut coûter trop cher après un pas. Une autre, sinon un second pas.
        if (!_plan.Ghost.Cards.Playable.Where(c => c.Definition.Targeting == CardTargeting.Self && c.Definition.Kind != CardKind.Status).ToList().Any(c => _plan.TryAddCard(c, null)) && steps.Count > 0)
        {
            _ = steps.Where(c => c.DistanceTo(steps[0]) == 1).Any(c => _plan.TryAddMove(c));
        }

        RefreshPlan();
        return TurnPlanner.FromSteps(_session, _hero, _plan.ToSteps());
    }

    /// <summary>Le deck est-il ouvert ?</summary>
    public bool DeckOpen => _deckMenu?.IsOpen == true;

    /// <summary>Une action de la file change de place. Si l'ordre voulu ne tient pas, rien ne bouge et on dit pourquoi.</summary>
    private void OnPlanSlotMoved(int from, int to)
    {
        if (!_awaitingPlayer || _plan is null || from == to || from < 0 || to < 0 || from >= _plan.Actions.Count || to >= _plan.Actions.Count)
        {
            return;
        }

        PlannedAction? blocked = _plan.Reorder(from, to);
        if (blocked is not null)
        {
            _refusal = blocked switch
            {
                PlannedCard card => $"Impossible dans cet ordre : « {card.Card.Definition.Name} » ne pourrait plus se jouer.",
                PlannedSwap => "Impossible dans cet ordre : il ne resterait pas de quoi changer d'arme.",
                PlannedTopple => "Impossible dans cet ordre : le rocher serait hors d'atteinte.",
                PlannedMove => "Impossible dans cet ordre : un déplacement ne pourrait plus se faire.",
                _ => "Impossible dans cet ordre : il ne resterait pas de quoi fuir.",
            };
            _refusalUntil = Godot.Time.GetTicksMsec() + RefusalMs;
        }

        _selected = null;
        Queue(blocked is null);
    }

    /// <summary>La consigne, ou pour un instant la raison d'un refus.</summary>
    private string HintOr(string hint) => Godot.Time.GetTicksMsec() < _refusalUntil ? _refusal : hint;

    /// <summary>Ouvre le deck (sondes : comme la touche).</summary>
    public void OpenDeck()
    {
        if (_deckMenu is null)
        {
            _deckMenu = new FightDeckMenu { Name = "FightDeckMenu" };
            AddChild(_deckMenu);
        }

        Combatant shown = Shown;
        HashSet<CardInstance> queued = Queued.OfType<PlannedCard>().Select(c => c.Card).ToHashSet();
        var entries = new List<FightDeckMenu.Entry>();
        void Add(string place, IEnumerable<CardInstance> cards) => entries.AddRange(cards.Select(c => new FightDeckMenu.Entry(
            place, c.Definition.Name, $"{View.CardCost(shown, c)} PD", HandText(c.Definition) ?? c.Definition.Description, ArtOf(c.Definition))));

        // La pioche se lit par ordre alphabétique : son ordre réel reste une surprise.
        Add("PRÉVUES CE TOUR", Queued.OfType<PlannedCard>().Select(c => c.Card));
        Add("EN MAIN", shown.Cards.Hand);
        Add("TOUJOURS PRÊTS", shown.Cards.ReadyStances);
        Add("À PORTÉE DE MAIN", shown.Cards.Belt);
        Add($"DANS LE DOS : {shown.Reserve?.Name.ToUpperInvariant()}", shown.Reserve?.Cards.Hand ?? Enumerable.Empty<CardInstance>());
        Add("DANS LA PIOCHE", shown.Cards.DrawPile.OrderBy(c => c.Definition.Name, StringComparer.CurrentCulture));
        Add("DÉFAUSSÉES", shown.Cards.Discard.Where(c => !queued.Contains(c)));
        Add("ÉPUISÉES", shown.Cards.Exhausted.Where(c => !queued.Contains(c)));
        _deckMenu.Open(entries, ComboLines(shown.UsesReserve), () => _preparing ? _preparationLeft : _clock.Remaining);
    }

    private void ShutDeck() => _deckMenu?.Shut();
}
