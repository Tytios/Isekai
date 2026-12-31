using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Hex;

namespace Isekai.Simulation.Combat;

/// <summary>Une action prévue dans la file du tour (§7.10), avec son coût en PD.</summary>
public abstract record PlannedAction(int Cost);

/// <summary>Déplacement prévu, avec le chemin calculé depuis la position précédente de la file.</summary>
public sealed record PlannedMove(HexCoord Destination, IReadOnlyList<HexCoord> Path) : PlannedAction(0);

/// <summary>Carte prévue ; la cible est un combattant du vrai combat (<c>null</c> : carte sur soi).</summary>
public sealed record PlannedCard(CardInstance Card, Combatant? Target, int Cost) : PlannedAction(Cost)
{
    /// <summary>Enchaînement que cette carte termine (§7.11) : son QTE s'ouvrira après elle.</summary>
    public ComboDefinition? Combo { get; init; }
}

/// <summary>Changement d'arme prévu.</summary>
public sealed record PlannedSwap(int Cost) : PlannedAction(Cost);

/// <summary>Rocher à renverser, depuis la position précédente de la file.</summary>
public sealed record PlannedTopple(HexCoord Rock, int Cost) : PlannedAction(Cost);

/// <summary>Tentative de fuite prévue. On peut encore se couvrir après, mais plus quitter la sortie.</summary>
public sealed record PlannedFlee() : PlannedAction(CombatSession.FleeCost);

/// <summary>
/// Composition d'un tour (notes de conception §7.10) : le joueur empile ses actions, voit leur
/// résultat exact, puis les valide d'un coup.
/// </summary>
/// <remarks>
/// <para>
/// Principe : chaque action est essayée sur une copie du combat (<see cref="CombatSession.CreatePreview"/>).
/// La copie sert à la fois de <b>règle</b> (l'action est-elle légale depuis la position du fantôme,
/// avec les PD restants ?) et d'<b>aperçu</b> (PV et parade des cibles après la file).
/// Aucune règle n'est donc dupliquée ici. Personne ne tombe dans cette copie : le joueur peut prévoir un coup de trop,
/// il partira dans le vide. À lui de compter.
/// </para>
/// <para>
/// Retirer une action rejoue les autres sur une copie neuve : celles qui ne tiennent plus
/// (cible hors de portée sans le déplacement retiré…) disparaissent aussi.
/// </para>
/// </remarks>
public sealed class TurnPlanner
{
    private readonly CombatSession _session;
    private readonly Combatant _actor;
    private readonly List<PlannedAction> _actions = new();
    private int _next = -1;

    public TurnPlanner(CombatSession session, Combatant actor)
    {
        _session = session;
        _actor = actor;
        Rebuild();
    }

    /// <summary>Le combat tel qu'il sera après la file (à lire, jamais à modifier de l'extérieur).</summary>
    public CombatSession Projected { get; private set; } = null!;

    /// <summary>Le combattant qui compose son tour, dans <see cref="Projected"/> (le « fantôme »).</summary>
    public Combatant Ghost { get; private set; } = null!;

    /// <summary>Celui qui compose, dans le vrai combat.</summary>
    public Combatant Actor => _actor;

    public IReadOnlyList<PlannedAction> Actions => _actions;

    public bool IsEmpty => _actions.Count == 0;

    /// <summary>La file finit déjà le tour (carte qui termine le tour) : plus rien ne s'ajoute.</summary>
    public bool TurnEnds => Projected.HasEndedTurn(Ghost) || Projected.IsOver;

    /// <summary>PD dépensés par la file.</summary>
    public int TotalCost => _actions.Sum(a => a.Cost);

    /// <summary>Le même combattant dans l'aperçu.</summary>
    public Combatant Project(Combatant real) => Projected.Combatants[IndexOf(_session, real)];

    /// <summary>Le combattant réel qui correspond à un combattant de l'aperçu.</summary>
    public Combatant Real(Combatant projected) => _session.Combatants[IndexOf(Projected, projected)];

    /// <summary>Ajoute un déplacement depuis la position du fantôme.</summary>
    public bool TryAddMove(HexCoord destination)
    {
        if (Projected.PathTo(Ghost, destination) is not { Count: > 0 } path)
        {
            return false;
        }

        return Try(new PlannedMove(destination, path));
    }

    /// <summary>Ajoute une carte, jouée depuis la position du fantôme sur une cible du vrai combat.</summary>
    public bool TryAddCard(CardInstance card, Combatant? target)
        => Ghost.Cards.Holds(card) && Try(new PlannedCard(card, target, Projected.CardCost(Ghost, card)));

    /// <summary>Ajoute un changement d'arme : les cartes de l'autre arme deviennent jouables dans la suite de la file.</summary>
    public bool TryAddSwap() => Try(new PlannedSwap(_session.SwapCostOf(Ghost)));

    /// <summary>Ajoute un rocher à renverser.</summary>
    public bool TryAddTopple(HexCoord rock) => Try(new PlannedTopple(rock, _session.Rules.ToppleCost));

    /// <summary>Ajoute la fuite (le fantôme doit finir sur une case de sortie).</summary>
    public bool TryAddFlee() => Try(new PlannedFlee());

    /// <summary>La fuite est dans la file.</summary>
    public bool Flees => _actions.Any(a => a is PlannedFlee);

    /// <summary>Retire l'action <paramref name="index"/> ; les suivantes devenues illégales tombent aussi.</summary>
    public void RemoveAt(int index)
    {
        if (index < 0 || index >= _actions.Count)
        {
            return;
        }

        _actions.RemoveAt(index);
        Rebuild();
    }

    /// <summary>
    /// Change l'ordre : l'action <paramref name="from"/> passe à la place <paramref name="to"/>. Tout ou rien : si une
    /// action ne peut plus se jouer dans cet ordre, la file reste comme elle était et on dit laquelle.
    /// </summary>
    /// <returns>L'action qui empêche ce nouvel ordre, ou <c>null</c> si tout tient.</returns>
    public PlannedAction? Reorder(int from, int to)
    {
        if (_next >= 0 || from == to || from < 0 || to < 0 || from >= _actions.Count || to >= _actions.Count)
        {
            return null;
        }

        List<PlannedAction> before = _actions.ToList();
        PlannedAction moved = _actions[from];
        _actions.RemoveAt(from);
        _actions.Insert(to, moved);
        List<PlannedAction> wanted = _actions.ToList();
        Rebuild();
        if (_actions.Count == wanted.Count)
        {
            return null;
        }

        // Rejouer la file laisse tomber ce qui ne tient plus : la première absente est la coupable.
        PlannedAction blocked = wanted.Where((action, i) => i >= _actions.Count || !IsSame(action, _actions[i])).First();
        _actions.Clear();
        _actions.AddRange(before);
        Rebuild();
        return blocked;
    }

    private static bool IsSame(PlannedAction a, PlannedAction b) => (a, b) switch
    {
        (PlannedMove x, PlannedMove y) => x.Destination == y.Destination,
        (PlannedCard x, PlannedCard y) => x.Card == y.Card,
        (PlannedFlee, PlannedFlee) => true,
        (PlannedSwap, PlannedSwap) => true,
        (PlannedTopple x, PlannedTopple y) => x.Rock == y.Rock,
        _ => false,
    };

    public void RemoveLast() => RemoveAt(_actions.Count - 1);

    public void Clear()
    {
        _actions.Clear();
        Rebuild();
    }

    /// <summary>
    /// La file tiendrait-elle encore si le combattant marchait d'abord jusqu'à cette case ? Marcher se fait tout de suite,
    /// les cartes prévues se jouent ensuite, de là-bas.
    /// </summary>
    public bool HoldsAfterWalk(HexCoord cell)
    {
        CombatSession trial = _session.CreatePreview(nobodyFalls: true);
        return trial.TryMove(trial.Combatants[IndexOf(_session, _actor)], cell) && _actions.All(action => TryOn(trial, action));
    }

    /// <summary>
    /// À appeler si le vrai combat a changé sans passer par la file : rejoue la file sur une
    /// copie neuve et garde ce qui reste légal.
    /// </summary>
    public void Refresh() => Rebuild();

    /// <summary>
    /// Joue la file sur le vrai combat, puis termine le tour s'il ne l'est pas déjà.
    /// Les événements partent sur le bus du vrai combat : l'écran les anime ensuite dans l'ordre.
    /// Sans QTE, les enchaînements déclenchés sont perdus (voir <see cref="ExecuteNext"/>).
    /// </summary>
    /// <returns>Nombre d'actions effectivement jouées (la file s'arrête à la première refusée).</returns>
    public int Execute()
    {
        while (ExecuteNext())
        {
        }

        int played = Played;
        Finish();
        return played;
    }

    /// <summary>
    /// Joue la prochaine action de la file sur le vrai combat. Exécution pas à pas : entre deux
    /// actions, l'écran joue le QTE d'un enchaînement déclenché
    /// (<see cref="CombatSession.ResolveCombo"/>), puis appelle <see cref="Finish"/> à la fin.
    /// </summary>
    /// <param name="skipRefused">Saute les actions devenues impossibles (l'autre héros a pris la case, ou abattu la cible) au lieu de s'arrêter.</param>
    /// <returns><c>false</c> quand la file est finie, ou arrêtée par une action refusée.</returns>
    public bool ExecuteNext(bool skipRefused = false)
    {
        _next = System.Math.Max(_next, 0);
        while (_next < _actions.Count && _session.CanAct(_actor))
        {
            PlannedAction action = _actions[_next++];
            if (Apply(_session, _actor, action, press: Presses(action)))
            {
                Played++;
                return true;
            }

            if (!skipRefused)
            {
                break;
            }
        }

        _next = _actions.Count;
        return false;
    }

    /// <summary>La dernière attaque du tour, s'il y a une ouverture.</summary>
    private bool Presses(PlannedAction action)
        => action is PlannedCard { Target: { } target } && Strikes(action) && CombatSession.CanPress(_actor, target) && !_actions.Skip(_next).Any(Strikes);

    /// <summary>Actions jouées par l'exécution en cours.</summary>
    public int Played { get; private set; }

    /// <summary>Vide la file une fois jouée et termine le tour, sauf si le combattant a encore à faire (marcher).</summary>
    public void Finish(bool endTurn = true)
    {
        if (endTurn && _session.CanAct(_actor))
        {
            _session.EndTurn(_actor);
        }

        _actions.Clear();
        _next = -1;
        Played = 0;
    }

    /// <summary>La file sous une forme qui voyage : elle se montre à l'autre joueur, ou se joue chez lui.</summary>
    public List<CombatStep> ToSteps() => _actions.Select(a => a switch
    {
        PlannedMove move => new MoveStep(_actor.Id, move.Destination.Q, move.Destination.R),
        PlannedCard card => CombatSession.StepOf(_actor, card.Card, card.Target),
        PlannedSwap => new SwapStep(_actor.Id),
        PlannedTopple topple => new ToppleStep(_actor.Id, topple.Rock.Q, topple.Rock.R),
        _ => (CombatStep)new FleeStep(_actor.Id),
    }).ToList();

    /// <summary>Recompose une file reçue. Une action impossible ici est ignorée : seule la simulation fait foi.</summary>
    public static TurnPlanner FromSteps(CombatSession session, Combatant actor, IEnumerable<CombatStep> steps)
    {
        var plan = new TurnPlanner(session, actor);
        foreach (CombatStep step in steps)
        {
            switch (step)
            {
                case MoveStep move:
                    plan.TryAddMove(new HexCoord(move.Q, move.R));
                    break;
                case CardStep card when CombatSession.CardOf(actor, card) is { } held:
                    plan.TryAddCard(held, session.ById(card.Target));
                    break;
                case SwapStep:
                    plan.TryAddSwap();
                    break;
                case ToppleStep topple:
                    plan.TryAddTopple(new HexCoord(topple.Q, topple.R));
                    break;
                case FleeStep:
                    plan.TryAddFlee();
                    break;
            }
        }

        return plan;
    }

    /// <summary>Cette carte vise quelqu'un qui, dans cette copie du combat, est déjà tombé.</summary>
    internal bool IsWasted(CombatSession trial, PlannedAction action) => action is PlannedCard { Target: { } target } && !trial.Combatants[IndexOf(_session, target)].IsActive;

    /// <summary>Essaie une action de cette file sur une autre copie du combat.</summary>
    internal bool TryOn(CombatSession trial, PlannedAction action) => Apply(trial, trial.Combatants[IndexOf(_session, _actor)], action);

    private bool Try(PlannedAction action)
    {
        if (_next >= 0 || TurnEnds || !Apply(Projected, Ghost, action))
        {
            return false;
        }

        // Fuir d'ici puis s'en aller ailleurs n'a pas de sens : l'action est refusée, la file reste comme elle était.
        if (Ghost.IsFleeing && !Projected.ExitCells.Contains(Ghost.Position))
        {
            Rebuild();
            return false;
        }

        // Enchaînement repéré dans l'aperçu : on l'affiche dans la file (le bonus, lui, dépend du QTE).
        if (action is PlannedCard card && Ghost.PendingCombo is { } pending)
        {
            action = card with { Combo = pending.Combo };
        }

        _actions.Add(action);
        return true;
    }

    private static bool Strikes(PlannedAction action) => action is PlannedCard { Target: not null } card && card.Card.Definition.Kind == CardKind.Attack;

    /// <summary>Applique une action à un combat (vrai ou copie), en traduisant la cible si besoin.</summary>
    /// <param name="session">Le vrai combat, ou une copie.</param>
    /// <param name="actor">Celui qui joue la file, dans ce combat-là.</param>
    /// <param name="action">L'action.</param>
    /// <param name="press">C'est sa dernière attaque du tour.</param>
    private bool Apply(CombatSession session, Combatant actor, PlannedAction action, bool press = false) => action switch
    {
        PlannedMove move => session.TryMove(actor, move.Destination),
        PlannedCard card => session.TryPlayCard(actor, card.Card, card.Target is null ? null : session.Combatants[IndexOf(_session, card.Target)], press),
        PlannedSwap => session.TrySwapWeapon(actor),
        PlannedTopple topple => session.TryTopple(actor, topple.Rock),
        PlannedFlee => session.TryFlee(actor),
        _ => false,
    };

    private void Rebuild()
    {
        Projected = _session.CreatePreview(nobodyFalls: true);
        Ghost = Project(_actor);
        List<PlannedAction> previous = _actions.ToList();
        _actions.Clear();
        foreach (PlannedAction action in previous)
        {
            // Une action rejouée depuis un autre point de départ change de chemin et de coût :
            // on la recalcule plutôt que de reprendre l'ancienne.
            switch (action)
            {
                case PlannedMove move:
                    TryAddMove(move.Destination);
                    break;
                case PlannedCard card:
                    TryAddCard(card.Card, card.Target);
                    break;
                case PlannedSwap:
                    TryAddSwap();
                    break;
                case PlannedTopple topple:
                    TryAddTopple(topple.Rock);
                    break;
                default:
                    TryAddFlee();
                    break;
            }
        }
    }

    private static int IndexOf(CombatSession session, Combatant combatant)
    {
        for (int i = 0; i < session.Combatants.Count; i++)
        {
            if (session.Combatants[i] == combatant)
            {
                return i;
            }
        }

        throw new System.ArgumentException($"{combatant} ne fait pas partie de ce combat.", nameof(combatant));
    }
}
