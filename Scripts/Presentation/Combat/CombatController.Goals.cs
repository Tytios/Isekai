using System.Linq;
using System.Threading.Tasks;
using Isekai.Core;
using Isekai.Presentation.World;
using Isekai.Simulation.Combat;

namespace Isekai.Presentation.Combat;

/// <summary>Le but du combat : une ligne en haut, celui qu'il désigne en doré, et l'arrivée des vagues.</summary>
public partial class CombatController
{
    private void SubscribeToGoals(System.Action<System.IDisposable> keep)
    {
        void On<T>(System.Func<T, Task> animate) => keep(_session.Events.Subscribe<T>(e => _pending.Enqueue(() => animate(e))));

        On<WaveArrivedEvent>(e =>
        {
            Log.Info(LogCategory, $"Vague {e.Number} sur {e.Total} : {string.Join(", ", e.Newcomers)}.");
            foreach (Combatant newcomer in e.Newcomers)
            {
                UnitView view = _views[newcomer];
                view.Visible = true;
                view.Armed = true;
                view.SnapTo(_grid.CellToWorld(newcomer.Position));
                view.FaceNow(_views[_hero].GlobalPosition);
                view.FadeIn();
                view.Puff();
                view.ShowFloatingText("EN RENFORT", DamageColor);
            }

            Game.Instance.Audio.PlayUi(UiSound.Notice);
            RefreshLabels();
            return Wait(0.7);
        });

        On<RitualEvent>(e =>
        {
            UnitView view = _views[e.Caster];
            view.ShowFloatingText(e.Interrupted ? "IL PERD LE FIL" : $"RITUEL {e.Step} / {e.Steps}", e.Interrupted ? GoldColor : StatusColor);
            if (!e.Interrupted)
            {
                view.Flash(new Godot.Color(StatusColor, 0.5f), 0.4);
            }

            RefreshGoal();
            return Wait(0.6);
        });

        On<GoalSettledEvent>(e =>
        {
            Log.Info(LogCategory, $"But {e.Goal.Kind} : {e.State}.");
            RefreshGoal();
            Game.Instance.Audio.PlayUi(e.State == FightGoalState.Reached ? UiSound.Notice : UiSound.Cancel);
            return Wait(0.3);
        });

        On<SurvivedEvent>(e =>
        {
            _views[e.Combatant].ShowFloatingText("TIENT DEBOUT !", GoldColor);
            return Wait(0.5);
        });

        On<StatusWardedEvent>(e =>
        {
            _views[e.Combatant].ShowFloatingText("ÇA NE PREND PAS", InfoColor);
            return Wait(0.35);
        });
    }

    private void RefreshGoal() => _hud.SetGoal(GoalText(), _session.GoalState);

    /// <summary>Ce qu'il y a à faire, en quelques mots : la ligne reste tout le combat, elle doit se lire d'un coup d'œil.</summary>
    private string GoalText()
    {
        if (_session.Goal is not { } goal)
        {
            return string.Empty;
        }

        string who = _session.ById(goal.Who)?.Name ?? string.Empty;
        int round = System.Math.Max(1, _session.Round);
        return (goal.Kind, _session.GoalState) switch
        {
            (FightGoalKind.Waves, _) => $"Vague {_session.WavesSeen} sur {_session.Waves.Count + 1}",
            (FightGoalKind.Thief, FightGoalState.Reached) => "Bourse reprise",
            (FightGoalKind.Thief, FightGoalState.Missed) => "Le voleur a filé",
            (FightGoalKind.Thief, _) => round >= goal.Rounds ? $"{who} s'enfuit avec la bourse !" : $"{who} a volé une bourse : il filera au tour {goal.Rounds}",
            (FightGoalKind.Hold, FightGoalState.Reached) => "Tu as tenu",
            (FightGoalKind.Hold, _) => goal.Rounds - round is var left and > 0 ? $"Tiens encore {left + 1} tours" : "Tiens jusqu'à la fin de ce tour",
            (FightGoalKind.Protect, FightGoalState.Missed) => $"{who} est à terre",
            (FightGoalKind.Protect, _) => $"Protège {who}",
            (FightGoalKind.Ritual, FightGoalState.Reached) => "Rituel interrompu",
            (FightGoalKind.Ritual, FightGoalState.Missed) => "Le rituel a réussi",
            _ => $"Rituel {_session.RitualStep} / {goal.Rounds} : blesse {who} pour le retarder",
        };
    }
}
