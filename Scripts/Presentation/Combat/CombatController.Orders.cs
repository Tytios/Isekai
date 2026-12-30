using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Network;

namespace Isekai.Presentation.Combat;

/// <summary>
/// Consignes aux alliés (§10) : trois ordres, donnés pendant que l'on compose son tour. Les
/// alliés jouent ensuite eux-mêmes ; seule compte la dernière consigne au moment de valider.
/// </summary>
public partial class CombatController
{
    // On a choisi « sur lui » : le prochain ennemi désigné sera la cible.
    private bool _pointing;

    private void OnOrderPressed(AllyOrderKind kind)
    {
        if (!_awaitingPlayer || !Commands)
        {
            return;
        }

        // Appuyer de nouveau sur la consigne en cours la retire.
        if (_pointing || _session.Order?.Kind == kind)
        {
            bool wasPointing = _pointing;
            _pointing = false;
            if (_session.Order?.Kind == kind)
            {
                GiveOrder(null);
                return;
            }

            if (wasPointing && kind == AllyOrderKind.Focus)
            {
                RefreshPlayerUi();
                return;
            }
        }

        if (kind != AllyOrderKind.Focus)
        {
            GiveOrder(kind);
            return;
        }

        // Un seul ennemi : inutile de le montrer du doigt.
        if (_session.EnemiesOf(_hero).ToList() is { Count: 1 } foes)
        {
            GiveOrder(kind, foes[0]);
            return;
        }

        _selected = null;
        _pointing = true;
        Game.Instance.Audio.PlayUi(UiSound.Select);
        RefreshPlayerUi();
    }

    /// <summary>Clic sur une case pendant la désignation. Vrai si le clic a servi à cela.</summary>
    private bool PointAt(HexCoord cell)
    {
        if (!_pointing)
        {
            return false;
        }

        _pointing = false;
        if (OccupantInView(cell) is { } occupant && occupant.Team != _hero.Team)
        {
            GiveOrder(AllyOrderKind.Focus, _plan!.Real(occupant));
        }
        else
        {
            Game.Instance.Audio.PlayUi(UiSound.Cancel);
            RefreshPlayerUi();
        }

        return true;
    }

    private void GiveOrder(AllyOrderKind? kind, Combatant? target = null)
    {
        if (Follows)
        {
            Link!.Send(new FightAskMessage(new OrderStep(_hero.Id, kind, target?.Id)));
            return;
        }

        if (!_session.TryGiveOrder(_hero, kind, target))
        {
            Game.Instance.Audio.PlayUi(UiSound.Error);
            return;
        }

        SayOrder(_hero, kind, target);
        RefreshPlayerUi();
    }

    /// <summary>Ceux d'à côté se battent pour eux-mêmes : on ne leur donne pas d'ordres.</summary>
    public bool Strangers { get; set; }

    /// <summary>
    /// On n'ordonne rien à un autre joueur, ni à un groupe qui a son meneur : seulement à ceux qu'on a engagés.
    /// </summary>
    private bool Commands => !Strangers && _session.AlliesOf(_hero).Any(a => a.Ai is not null && !a.FollowsCaptain);

    private void SayOrder(Combatant leader, AllyOrderKind? kind, Combatant? target)
    {
        Game.Instance.Audio.PlayUi(UiSound.Confirm);
        _views[leader].Say(kind switch
        {
            AllyOrderKind.Protect when target is not null && target != leader => $"Couvrez {target.Name} !",
            AllyOrderKind.Protect => "Protégez-moi !",
            AllyOrderKind.Focus => $"Tous sur {target!.Name} !",
            AllyOrderKind.FallBack => "Reculez !",
            _ => "Faites à votre idée.",
        });
    }

    private bool HandleOrderKey(Key key)
    {
        AllyOrderKind? kind = key switch
        {
            Key.F1 => AllyOrderKind.Protect,
            Key.F2 => AllyOrderKind.Focus,
            Key.F3 => AllyOrderKind.FallBack,
            _ => null,
        };
        if (kind is not { } order)
        {
            return false;
        }

        OnOrderPressed(order);
        return true;
    }

    /// <summary>Ce que le meneur demande, en une ligne ; vide quand personne d'autre ne mène.</summary>
    private (string Name, string Order)? CaptainWords() => _session.Captain is not { } captain ? null : (captain.Name, _session.CaptainOrder switch
    {
        { Kind: AllyOrderKind.Focus, Target: { IsActive: true } marked } => $"Tous sur {marked.Name} !",
        { Kind: AllyOrderKind.Protect } order => order.Leader == captain ? "Protégez-moi !" : $"Couvrez {order.Leader.Name} !",
        { Kind: AllyOrderKind.FallBack } => "Reculez !",
        _ => "Faites à votre idée.",
    });

    private void RefreshOrders()
    {
        _hud.SetCaptain(_awaitingPlayer && !Commands ? CaptainWords() : null);
        _hud.SetOrders(_awaitingPlayer && Commands, _session.Order is { } order && order.Target is null or { IsActive: true } ? order.Kind : null, _pointing, _session.Order?.Target?.Name);
    }
}
