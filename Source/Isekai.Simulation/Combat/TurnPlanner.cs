using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Hex;

namespace Isekai.Simulation.Combat;

/// <summary>Une action prévue dans la file du tour (§7.10), avec son coût en PD.</summary>
public abstract record PlannedAction(int Cost);

/// <summary>Déplacement prévu, avec le chemin calculé depuis la position précédente de la file.</summary>
public sealed record PlannedMove(HexCoord Destination, IReadOnlyList<HexCoord> Path, int Cost) : PlannedAction(Cost);

/// <summary>Carte prévue ; la cible est un combattant du vrai combat (<c>null</c> : carte sur soi).</summary>
public sealed record PlannedCard(CardInstance Card, Combatant? Target, int Cost) : PlannedAction(Cost);

/// <summary>Tentative de fuite prévue (dernière action possible du tour).</summary>
public sealed record PlannedFlee() : PlannedAction(0);

/// <summary>
/// Composition d'un tour (notes de conception §7.10) : le joueur empile ses actions, voit leur
/// résultat exact, puis les valide d'un coup.
/// </summary>
/// <remarks>
/// <para>
/// Principe : chaque action est essayée sur une copie du combat (<see cref="CombatSession.CreatePreview"/>).
/// La copie sert à la fois de <b>règle</b> (l'action est-elle légale depuis la position du fantôme,
/// avec les PD restants ?) et d'<b>aperçu</b> (PV et parade des cibles après la file).
/// Aucune règle n'est donc dupliquée ici.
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

    public IReadOnlyList<PlannedAction> Actions => _actions;

    public bool IsEmpty => _actions.Count == 0;

    /// <summary>La file finit déjà le tour (carte qui termine le tour, fuite) : plus rien ne s'ajoute.</summary>
    public bool TurnEnds => Projected.PreviewTurnOver || Projected.IsOver;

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

        int cost = Projected.MoveCost(Ghost, path.Count);
        return Try(new PlannedMove(destination, path, cost));
    }

    /// <summary>Ajoute une carte, jouée depuis la position du fantôme sur une cible du vrai combat.</summary>
    public bool TryAddCard(CardInstance card, Combatant? target)
        => Ghost.Cards.Hand.Contains(card) && Try(new PlannedCard(card, target, Projected.CardCost(Ghost, card)));

    /// <summary>Ajoute la fuite (le fantôme doit finir sur une case de sortie).</summary>
    public bool TryAddFlee() => Try(new PlannedFlee());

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

    public void RemoveLast() => RemoveAt(_actions.Count - 1);

    public void Clear()
    {
        _actions.Clear();
        Rebuild();
    }

    /// <summary>
    /// À appeler si le vrai combat a changé sans passer par la file : rejoue la file sur une
    /// copie neuve et garde ce qui reste légal.
    /// </summary>
    public void Refresh() => Rebuild();

    /// <summary>
    /// Joue la file sur le vrai combat, puis termine le tour s'il ne l'est pas déjà.
    /// Les événements partent sur le bus du vrai combat : l'écran les anime ensuite dans l'ordre.
    /// </summary>
    /// <returns>Nombre d'actions effectivement jouées (la file s'arrête à la première refusée).</returns>
    public int Execute()
    {
        int played = 0;
        foreach (PlannedAction action in _actions)
        {
            if (_session.IsOver || _session.Current != _actor || !Apply(_session, _actor, action))
            {
                break;
            }

            played++;
        }

        if (!_session.IsOver && _session.Current == _actor)
        {
            _session.EndTurn(_actor);
        }

        _actions.Clear();
        return played;
    }

    private bool Try(PlannedAction action)
    {
        if (TurnEnds || !Apply(Projected, Ghost, action))
        {
            return false;
        }

        _actions.Add(action);
        return true;
    }

    /// <summary>Applique une action à un combat (vrai ou copie), en traduisant la cible si besoin.</summary>
    private bool Apply(CombatSession session, Combatant actor, PlannedAction action) => action switch
    {
        PlannedMove move => session.TryMove(actor, move.Destination),
        PlannedCard card => session.TryPlayCard(actor, card.Card, card.Target is null ? null : session.Combatants[IndexOf(_session, card.Target)]),
        PlannedFlee => session.TryFlee(actor),
        _ => false,
    };

    private void Rebuild()
    {
        Projected = _session.CreatePreview();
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
