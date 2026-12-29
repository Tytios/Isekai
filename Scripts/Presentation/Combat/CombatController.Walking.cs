using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Presentation.World;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Network;

namespace Isekai.Presentation.Combat;

/// <summary>
/// Marcher en combat (§7.4, demande de l'auteur du 28/12/2026) : c'est la seule action qui se fait tout de suite. Les
/// cartes, elles, attendent dans la file qu'on valide le tour.
/// </summary>
public partial class CombatController
{
    /// <summary>Temps (s) laissé à l'autre écran pour confirmer un pas avant de rendre la main.</summary>
    private const double WalkReplySeconds = 4;

    /// <summary>Quand se fera un déplacement demandé, vu ce qui est déjà prévu.</summary>
    private enum WalkTiming
    {
        /// <summary>De là-bas, les cartes prévues ne porteraient plus, et elles ne peuvent pas passer devant.</summary>
        Never,
        Now,

        /// <summary>Frapper puis se retirer : la file se joue d'abord, puis le héros marche, et son tour continue.</summary>
        AfterCards,
    }

    /// <summary>Où aller une fois la file jouée.</summary>
    private HexCoord? _walkAfter;
    private ulong _walkAskedUntil;

    /// <summary>L'ennemi a frappé le premier : la préparation le dit.</summary>
    public bool Ambushed { get; set; }

    /// <summary>Cases où le héros peut aller, maintenant ou après sa file, avec le nombre de pas.</summary>
    private Dictionary<HexCoord, int> CellsToWalk(TurnPlanner plan)
    {
        Dictionary<HexCoord, int> cells = _session.ReachableCells(_hero);
        if (!plan.IsEmpty && !plan.TurnEnds && !plan.Flees && Link is null)
        {
            foreach ((HexCoord cell, int steps) in plan.Projected.ReachableCells(plan.Ghost))
            {
                cells.TryAdd(cell, steps);
            }
        }

        cells.Remove(_hero.Position);
        return cells.Where(c => OccupantInView(c.Key) is null).ToDictionary(c => c.Key, c => c.Value);
    }

    private WalkTiming WalkWhen(HexCoord cell)
    {
        if (_plan is not { } plan || !_reachable.ContainsKey(cell))
        {
            return WalkTiming.Never;
        }

        if (plan.IsEmpty || plan.HoldsAfterWalk(cell))
        {
            return WalkTiming.Now;
        }

        // À deux, les files se jouent ensemble : personne ne peut faire passer la sienne devant.
        return Link is null && !plan.TurnEnds && !plan.Flees && plan.Projected.ReachableCells(plan.Ghost).ContainsKey(cell) ? WalkTiming.AfterCards : WalkTiming.Never;
    }

    /// <summary>Va sur cette case, tout de suite ou une fois les cartes prévues jouées.</summary>
    private void Walk(HexCoord cell)
    {
        if (Time.GetTicksMsec() < _walkAskedUntil)
        {
            return;
        }

        switch (WalkWhen(cell))
        {
            case WalkTiming.Now when Follows:
                // Celui qui mène fait le pas, et la réponse déplace le héros ici aussi.
                _walkAskedUntil = Time.GetTicksMsec() + (ulong)(WalkReplySeconds * 1000);
                Game.Instance.Audio.PlayUi(UiSound.Select);
                Link!.Send(new FightAskMessage(new MoveStep(_hero.Id, cell.Q, cell.R)));
                break;
            case WalkTiming.Now when _session.TryMove(_hero, cell):
                Game.Instance.Audio.PlayUi(UiSound.Select);
                ShowWalk();
                break;
            case WalkTiming.AfterCards:
                Game.Instance.Audio.PlayUi(UiSound.Select);
                _walkAfter = cell;
                _runningPlan = _plan;
                _plan = null;
                _selected = null;
                Pump();
                break;
            default:
                Game.Instance.Audio.PlayUi(UiSound.Error);
                break;
        }
    }

    /// <summary>
    /// Anime ce qui vient de se passer pendant qu'on compose, puis rend la main avec la même file. Un pas peut finir le
    /// combat (le feu, une lance en arrêt) : la boucle principale reprend alors.
    /// </summary>
    private async void ShowWalk()
    {
        if (_pumping)
        {
            // La boucle principale tourne déjà : elle animera ce pas à son tour.
            return;
        }

        _pumping = true;
        _awaitingPlayer = false;
        _selected = null;
        _grid.SetHintOverlay(Array.Empty<(HexCoord, Color)>());
        if (_ghost is not null)
        {
            _ghost.Visible = false;
        }

        try
        {
            await PlayPendingEvents();
        }
        catch (Exception exception)
        {
            Log.Error(LogCategory, $"Erreur pendant un déplacement : {exception}");
        }
        finally
        {
            _pumping = false;
        }

        RefreshLabels();
        if (_left)
        {
            Close();
            return;
        }

        if (_plan is null || _session.IsOver || !_session.CanAct(_hero))
        {
            _plan = null;
            Pump();
            return;
        }

        _plan.Refresh();
        _awaitingPlayer = true;
        _hovered = AimedCell();
        RefreshPlan();
        RefreshOther();
    }

    /// <summary>Marche jusqu'à la sortie la plus proche, comme d'un clic (sondes). Faux si aucune n'est à portée.</summary>
    public bool WalkToExit()
    {
        HexCoord? exit = _reachable.Keys.Where(_session.ExitCells.Contains).OrderBy(c => _reachable[c]).ThenBy(c => c.Q).ThenBy(c => c.R).Cast<HexCoord?>().FirstOrDefault();
        if (exit is { } cell)
        {
            Walk(cell);
        }

        return exit is not null;
    }

    /// <summary>Va sur une case à portée, la plus proche de l'ennemi, comme d'un clic (sondes). Renvoie la case.</summary>
    public HexCoord? WalkSomewhere()
    {
        HexCoord? cell = _reachable.Keys.OrderBy(c => _session.EnemiesOf(_hero).Select(e => e.Position.DistanceTo(c)).DefaultIfEmpty(0).Min()).ThenBy(c => c.Q).ThenBy(c => c.R).Cast<HexCoord?>().FirstOrDefault();
        if (cell is { } wanted)
        {
            Walk(wanted);
        }

        return cell;
    }
}
