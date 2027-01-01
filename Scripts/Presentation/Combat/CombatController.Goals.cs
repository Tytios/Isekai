using System.Linq;
using System.Threading.Tasks;
using Godot;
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
                Game.Instance.Audio.Play(Sfx.CastArcane);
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

        On<BlowAnnouncedEvent>(e =>
        {
            Log.Info(LogCategory, $"{e.Master} prépare « {e.Name} » sur {e.Cells.Count} cases.");
            _ground?.Threaten(e.Cells);
            _views[e.Master].ShowFloatingText(e.Name.ToUpperInvariant(), DamageColor);
            _views[e.Master].Flash(new Godot.Color(DamageColor, 0.5f), 0.5);
            Game.Instance.Audio.PlayUi(UiSound.Notice);
            RefreshGoal();
            StageBlow(_views[e.Master].GlobalPosition);
            // « --hold-blow » : le temps d'une photo.
            return Wait(System.Array.IndexOf(Godot.OS.GetCmdlineUserArgs(), "--hold-blow") >= 0 ? 60 : 0.8);
        });

        On<BlowFellEvent>(e =>
        {
            _ground?.Threaten(System.Array.Empty<Isekai.Simulation.Hex.HexCoord>());
            _rig?.AddTrauma(0.75f * Feel.ShakeScale);
            Game.Instance.Audio.Play(Sfx.Heavy, 2f);
            foreach (Isekai.Simulation.Hex.HexCoord cell in e.Cells)
            {
                _ground?.Burst(cell);
            }

            _views[e.Master].ShowFloatingText(e.Hit ? e.Name.ToUpperInvariant() : "DANS LE VIDE", e.Hit ? DamageColor : GoldColor);
            RefreshGoal();
            return Wait(0.45);
        });

        On<MasterEnragedEvent>(e =>
        {
            Log.Info(LogCategory, $"{e.Master} est en colère.");
            UnitView view = _views[e.Master];
            view.ShowFloatingText(e.Cry, GoldColor);
            view.Flash(new Godot.Color(DamageColor, 0.7f), 0.8);
            view.Puff();
            _rig?.AddTrauma(0.5f * Feel.ShakeScale);
            return Wait(1.3);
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

    /// <summary>Temps (s) passé à regarder l'officiant quand le combat s'ouvre.</summary>
    private const double RitualGlance = 1.5;

    /// <summary>
    /// Dès la première image, on sait qui officie et ce qu'il prépare : la vue va le chercher, et il l'annonce. Sans cela,
    /// le premier signe n'arrivait qu'à son tour.
    /// </summary>
    private void AnnounceRitual()
    {
        if (_chanter is not { } chanter || !_views.TryGetValue(chanter, out UnitView? view))
        {
            return;
        }

        // Après le fondu d'entrée et le « Par surprise » du début : l'un et l'autre la cachaient.
        GetTree().CreateTimer(1.9).Timeout += () =>
        {
            if (!IsInstanceValid(this) || !IsInstanceValid(view) || !chanter.IsAlive)
            {
                return;
            }

            view.ShowFloatingText("COMMENCE UN RITUEL", StatusColor);
            view.Flash(new Godot.Color(StatusColor, 0.6f), 0.8);
            Game.Instance.Audio.Play(Sfx.CastArcane);
            StageBlow(view.GlobalPosition, RitualGlance, soft: false);
        };
    }

    /// <summary>Ce que le rituel fait venir.</summary>
    private string Summoned => _session.Waves.Count > 0 && _session.Waves[0].Count > 0 ? _session.Waves[0][0].Name : "Quelque chose";

    private const string ChantStance = "Ranged_Magic_Spellcasting_Long";

    private MeshInstance3D? _chantRing;
    private Combatant? _chanter;

    /// <summary>Ce que le monde rappelle quand le combat n'a pas de but à lui (une épreuve, et si elle tient encore).</summary>
    public System.Func<(string Text, FightGoalState State)>? Reminder { get; set; }

    private void RefreshGoal()
    {
        string text = GoalText();
        (string Text, FightGoalState State) line = text.Length == 0 && Reminder is not null ? Reminder() : (text, _session.GoalState);
        _hud.SetGoal(line.Text, line.State);
        ShowChant();
    }

    /// <summary>
    /// Un rituel se voit de loin : l'officiant incante, les bras levés, dans un cercle qui brille plus fort à chaque cran.
    /// Sans cela, il avait juste l'air d'avoir cessé de se battre (remarque de l'auteur, 31/12/2026).
    /// </summary>
    private void ShowChant()
    {
        Combatant? chanter = _session.Goal is { Kind: FightGoalKind.Ritual } goal && _session.ById(goal.Who) is { IsActive: true } caster && _session.IsChanting(caster) ? caster : null;
        if (_chanter is { } before && before != chanter)
        {
            Relax(before);
        }

        _chanter = chanter;
        if (_chantRing is not null)
        {
            _chantRing.Visible = chanter is not null;
        }

        if (chanter is null || !_views.TryGetValue(chanter, out UnitView? view))
        {
            return;
        }

        if (view.Posture != ChantStance && view.CanPlay(ChantStance))
        {
            view.Posture = ChantStance;
        }

        if (_chantRing is null)
        {
            _chantRing = new MeshInstance3D
            {
                Mesh = new TorusMesh { InnerRadius = 0.78f, OuterRadius = 0.86f, Rings = 6, RingSegments = 4 },
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Position = Vector3.Up * 0.06f,
            };
            _chantRing.AddChild(new OmniLight3D { LightColor = StatusColor, OmniRange = 3.2f, Position = Vector3.Up * 0.5f });
            view.AddChild(_chantRing);
            Tween turning = _chantRing.CreateTween().SetLoops();
            turning.TweenProperty(_chantRing, "rotation:y", Mathf.Tau, 5.0).From(0f);
        }

        float strength = 1f + (1.2f * _session.RitualStep);
        _chantRing.MaterialOverride = new StandardMaterial3D { AlbedoColor = StatusColor, EmissionEnabled = true, Emission = StatusColor, EmissionEnergyMultiplier = strength, ShadingMode = BaseMaterial3D.ShadingModeEnum.PerPixel };
        _chantRing.GetChild<OmniLight3D>(0).LightEnergy = strength;
    }

    /// <summary>Ce qu'il y a à faire, en quelques mots : la ligne reste tout le combat, elle doit se lire d'un coup d'œil.</summary>
    private string GoalText()
    {
        if (_session.Goal is not { } goal)
        {
            // Un maître n'a pas de but à part : la ligne ne sert que tant que ses cases rougeoient.
            return _session.Blow.Count > 0 ? $"{_session.Master!.Name} : quitte les cases rouges" : string.Empty;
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
            _ => goal.Rounds - _session.RitualStep is var left and > 1 ? $"Rituel : {Summoned} dans {left} tours. Blesse {who} !" : $"Rituel : {Summoned} au prochain tour. Blesse {who} !",
        };
    }
}
