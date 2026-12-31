using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Hex;

namespace Isekai.Simulation.Combat;

/// <summary>
/// Buts et vagues (§8.3). Tout se décide ici, à des moments fixes (début de tour de table, début de tour, mort), sans
/// nouveau hasard : l'autre joueur, qui rejoue les mêmes gestes, voit donc arriver les mêmes ennemis aux mêmes cases.
/// </summary>
public sealed partial class CombatSession
{
    private IReadOnlyList<IReadOnlyList<Combatant>> _waves = Array.Empty<IReadOnlyList<Combatant>>();

    // Prochaine vague à entrer, tour de la dernière arrivée (l'acharnement se compte depuis elle), et PV de l'officiant à son dernier tour.
    private int _nextWave;
    private int _freshSince;
    private int _casterHp;

    // Blessé, l'officiant a lâché son rituel pour ce tour : il se bat.
    private bool _casterRoused;

    /// <summary>Ce que ce combat demande de plus que de vaincre (<c>null</c> : rien).</summary>
    public FightGoal? Goal { get; init; }

    public FightGoalState GoalState { get; private set; }

    /// <summary>Ceux qui attendent hors du terrain. Pour un rituel : ce qu'il appelle.</summary>
    public IReadOnlyList<IReadOnlyList<Combatant>> Waves
    {
        get => _waves;
        init => _waves = value;
    }

    /// <summary>Vagues déjà entrées, la première troupe comprise.</summary>
    public int WavesSeen => _nextWave + 1;

    /// <summary>Des ennemis arriveront encore, quoi qu'il se passe.</summary>
    public bool MoreToCome => Goal?.Kind is FightGoalKind.Waves or FightGoalKind.Hold && _nextWave < _waves.Count;

    /// <summary>Crans du rituel déjà franchis.</summary>
    public int RitualStep { get; private set; }

    /// <summary>Celui que le but désigne, s'il est encore là.</summary>
    public Combatant? Marked => Goal is { Who: >= 0 } goal ? _combatants.FirstOrDefault(c => c.Id == goal.Who && c.IsActive) : null;

    /// <summary>Il officie : il ne fait rien d'autre. Sauf si on vient de le blesser : il perd le fil, et rend le coup.</summary>
    public bool IsChanting(Combatant combatant) => LeadsRitual(combatant) && !CasterIsHurt(combatant) && !(_casterRoused && Current == combatant);

    private bool LeadsRitual(Combatant combatant) => GoalState == FightGoalState.Open && Goal is { Kind: FightGoalKind.Ritual } goal && goal.Who == combatant.Id;

    private bool CasterIsHurt(Combatant caster) => caster.Hp < (_casterHp > 0 ? _casterHp : caster.MaxHp);

    /// <summary>Le voleur a repris son souffle : il file avec la bourse.</summary>
    public bool IsMakingOff(Combatant combatant) => GoalState == FightGoalState.Open && Goal is { Kind: FightGoalKind.Thief } goal && goal.Who == combatant.Id && Round >= goal.Rounds;

    private void SettleGoal(FightGoalState state)
    {
        if (Goal is not { } goal || GoalState != FightGoalState.Open)
        {
            return;
        }

        GoalState = state;
        Events.Publish(new GoalSettledEvent(goal, state));
    }

    /// <summary>Quelqu'un vient de quitter le terrain, mort ou enfui.</summary>
    private void TrackGoal(Combatant gone)
    {
        if (Goal is not { } goal || goal.Who != gone.Id)
        {
            return;
        }

        bool missed = goal.Kind == FightGoalKind.Protect || (goal.Kind == FightGoalKind.Thief && gone.HasFled);
        SettleGoal(missed ? FightGoalState.Missed : FightGoalState.Reached);
    }

    /// <summary>Un tour de table commence : le délai à tenir est-il passé, une vague entre-t-elle ?</summary>
    private void KeepGoal()
    {
        if (Goal is not { } goal)
        {
            return;
        }

        if (goal.Kind == FightGoalKind.Hold && Round > goal.Rounds)
        {
            // Ils se lassent : ceux qui restent s'en vont, et reviendront un autre jour.
            _nextWave = _waves.Count;
            SettleGoal(FightGoalState.Reached);
            foreach (Combatant foe in _combatants.Where(c => c.IsActive && c.Team != Team.Players).ToList())
            {
                foe.HasFled = true;
                foe.Prepared = null;
                Events.Publish(new CombatantFledEvent(foe));
            }

            UpdateOutcome();
            return;
        }

        if (!MoreToCome)
        {
            return;
        }

        bool clear = !_combatants.Any(c => c.IsActive && c.Team != Team.Players);
        int pace = goal.Kind == FightGoalKind.Hold ? 2 : goal.Rounds;
        if (clear || (pace > 0 && Round - Math.Max(1, _freshSince) >= pace))
        {
            CallWave(clear);
        }
    }

    /// <summary>La vague suivante entre par le bord le plus loin des héros. Avoir fait place nette laisse souffler un peu.</summary>
    private void CallWave(bool clear)
    {
        if (_nextWave >= _waves.Count)
        {
            return;
        }

        IReadOnlyList<Combatant> wave = _waves[_nextWave++];
        _freshSince = Round;
        List<Combatant> players = _combatants.Where(c => c.IsActive && c.Team == Team.Players).ToList();
        int Away(HexCoord cell) => players.Count == 0 ? 0 : players.Min(p => p.Position.DistanceTo(cell));
        List<HexCoord> free = _exitCells.Where(c => CanStand(c) && !IsOccupied(c)).OrderByDescending(Away).ThenBy(c => c.Q).ThenBy(c => c.R).ToList();
        if (free.Count < wave.Count)
        {
            free = free.Concat(Arena.Coords.Where(c => !_exitCells.Contains(c) && CanStand(c) && !IsOccupied(c)).OrderByDescending(Away).ThenBy(c => c.Q).ThenBy(c => c.R)).ToList();
        }

        List<HexCoord> doors = free.Count == 0 ? free : free.OrderBy(c => c.DistanceTo(free[0])).ThenBy(c => c.Q).ThenBy(c => c.R).ToList();
        var arrived = new List<Combatant>();
        foreach ((Combatant newcomer, HexCoord door) in wave.Zip(doors))
        {
            newcomer.Position = door;
            newcomer.Cards.RefillHand(Rules.HandSize, _random);
            _combatants.Add(newcomer);
            arrived.Add(newcomer);
        }

        Events.Publish(new WaveArrivedEvent(arrived, WavesSeen, _waves.Count + 1));
        if (clear)
        {
            foreach (Combatant hero in players.Where(p => p.Ai is null))
            {
                Heal(hero, Math.Max(1, (int)MathF.Round(hero.MaxHp * Rules.WaveRelief)));
            }
        }
    }

    /// <summary>Tour de l'officiant : blessé depuis le dernier, il a perdu le fil ; sinon le rituel avance.</summary>
    private void Chant(Combatant caster)
    {
        if (!LeadsRitual(caster))
        {
            return;
        }

        bool hurt = CasterIsHurt(caster);
        _casterRoused = hurt;
        _casterHp = caster.Hp;
        RitualStep += hurt ? 0 : 1;
        Events.Publish(new RitualEvent(caster, RitualStep, Goal!.Rounds, hurt));
        if (RitualStep >= Goal.Rounds)
        {
            SettleGoal(FightGoalState.Missed);
            CallWave(clear: false);
        }
    }
}
