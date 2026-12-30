using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Isekai.Core;
using Isekai.Presentation.World;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Hex;

namespace Isekai.Presentation.Combat;

/// <summary>
/// Le terrain comme arme à l'écran (§7.14) : poussées, chocs, chutes, sol qui brûle ou qui gèle,
/// et ce que le plan du tour en montre d'avance.
/// </summary>
public partial class CombatController
{
    private static readonly Color FireColor = new(1f, 0.55f, 0.2f);
    private static readonly Color NextFireColor = new(1f, 0.5f, 0.12f, 0.5f);
    private static readonly Color CurrentColor = new(0.55f, 0.85f, 1f, 0.75f);
    private static readonly Color PushColor = new(1f, 0.784f, 0.341f, 0.6f);
    private static readonly Color FoeGhostColor = new(1f, 0.45f, 0.2f, 0.5f);

    // Où finira chaque ennemi que la file repousse.
    private readonly Dictionary<Combatant, UnitView> _foeGhosts = new();
    private CombatGroundView? _ground;

    private void SubscribeToTerrain(Action<IDisposable> keep)
    {
        void On<T>(Func<T, Task> animate) => keep(_session.Events.Subscribe<T>(e => _pending.Enqueue(() => animate(e))));

        _ground = new CombatGroundView(_grid);
        if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--flooded") >= 0)
        {
            // Pour une photo : deux couronnes déjà sous l'eau, sans rien changer au combat.
            CombatGroundView shown = _ground;
            int edge = _session.Arena.Coords.Max(c => c.DistanceTo(HexCoord.Zero));
            Callable.From(() => _session.Arena.Coords.Where(c => _session.HeightOf(c) == 0 && c.DistanceTo(HexCoord.Zero) >= edge - 1).ToList().ForEach(shown.Flood)).CallDeferred();
        }

        _grid.AddChild(_ground);

        On<GroundChangedEvent>(e =>
        {
            _ground.Show(e.Cell, e.Kind);
            return Task.CompletedTask;
        });

        On<CombatantPushedEvent>(async e =>
        {
            UnitView view = _views[e.Target];
            if (e.End == PushEnd.Held)
            {
                view.ShowFloatingText("TROP LOURD", InfoColor);
                await Wait(0.25);
                return;
            }

            List<Vector3> path = e.Path.Select(_grid.CellToWorld).ToList();
            if (path.Count > 0)
            {
                view.Puff();
                await view.Shove(path);
            }

            if (e.End is PushEnd.Wall or PushEnd.Fighter)
            {
                view.Puff();
                _rig?.AddTrauma(0.3f * Feel.ShakeScale);
                Game.Instance.Audio.Play(Sfx.Heavy, -2f);
            }
        });

        On<RockToppledEvent>(async e =>
        {
            Game.Instance.Audio.Play(Sfx.Heavy, -5f, 0.8f);
            await _grid.RollRock(e.Rock, e.Path, e.Struck?.Position, e.Sinks);
            _rig?.AddTrauma(0.3f * Feel.ShakeScale);
            Game.Instance.Audio.Play(e.Sinks ? Sfx.Splash : Sfx.Heavy, -3f, 0.9f);
            if (!e.Sinks)
            {
                _ground!.Burst(e.Path.Count > 0 ? e.Path[^1] : e.Rock);
            }

            DrawZone();
        });

        On<TreeFelledEvent>(async e =>
        {
            Game.Instance.Audio.Play(Sfx.Heavy, -8f, 0.7f);
            await _grid.FellTree(e.Tree, e.Path.Count > 0 ? e.Path[0] : e.Tree + (e.Tree - e.Source.Position));
            _rig?.AddTrauma(0.45f * Feel.ShakeScale);
            Game.Instance.Audio.Play(Sfx.Heavy, 0f, 0.8f);
            foreach (HexCoord cell in e.Path)
            {
                _ground!.Burst(cell);
            }

            DrawZone();
        });

        On<FlourishedEvent>(e =>
        {
            _views[e.Combatant].ShowFloatingText(FlourishName(e.Flourish), GoldColor);
            return Wait(0.2);
        });

        On<CurrentRanEvent>(e =>
        {
            _ground!.Arc(e.From, e.Struck.Select(c => _views[c].GlobalPosition));
            Game.Instance.Audio.Play(Sfx.CastArcane, -4f, 1.5f);
            return Wait(0.35);
        });

        On<CombatantSoakedEvent>(e =>
        {
            _views[e.Combatant].ShowFloatingText($"À L'EAU   −{e.LostPoints} PD", BlockColor);
            _views[e.Combatant].Burst(Vector3.Up, new Color(0.6f, 0.85f, 1f), 20, 2.6f);
            return Wait(0.45);
        });

        keep(_session.Events.Subscribe<PincerEvent>(e => Say(e.Target, "EN TENAILLE", GoldColor)));

        keep(_session.Events.Subscribe<PointsRobbedEvent>(e => Say(e.Target, $"−{e.Points} PD", GoldColor)));

        keep(_session.Events.Subscribe<QuickenedEvent>(e => Say(e.Combatant, $"+{e.Steps} PAS", InfoColor)));

        On<PlacesTradedEvent>(async e =>
        {
            // Les cases sont déjà échangées : chacun saute vers la sienne.
            (UnitView one, UnitView two) = (_views[e.Source], _views[e.Target]);
            (Vector3 from, Vector3 to) = (two.GlobalPosition, one.GlobalPosition);
            one.Puff();
            two.Puff();
            Game.Instance.Audio.Play(Sfx.CastArcane, -4f, 1.4f);
            await Task.WhenAll(one.Shove(new List<Vector3> { from }), two.Shove(new List<Vector3> { to }));
        });

        On<AllyGuardedEvent>(e =>
        {
            _views[e.Guard].ShowFloatingText("S'INTERPOSE", GoldColor);
            _views[e.Guard].Flash(new Color(GoldColor, 0.5f), 0.25);
            return Wait(0.3);
        });

        keep(_session.Events.Subscribe<TerrainDamageEvent>(e =>
        {
            // Copie : l'état aura changé quand l'animation jouera.
            int hpAfter = e.Combatant.Hp;
            _pending.Enqueue(() =>
            {
                UnitView view = _views[e.Combatant];
                (string text, Color color, Sfx sound) = e.Cause switch
                {
                    TerrainHarm.Shock => ("CHOC", GoldColor, Sfx.Heavy),
                    TerrainHarm.Fall => ("CHUTE", GoldColor, Sfx.Fall),
                    TerrainHarm.Pact => ("TRIBUT", FireColor, Sfx.Hit),
                    TerrainHarm.Current => ("COURANT", CurrentColor, Sfx.CastArcane),
                    TerrainHarm.Boulder => ("ÉCRASÉ", GoldColor, Sfx.Heavy),
                    TerrainHarm.Thorns => ("ÉPINES", GoldColor, Sfx.Hit),
                    _ => ("BRÛLURE", FireColor, Sfx.HitFire),
                };
                view.PopNumber(e.Damage.ToString(System.Globalization.CultureInfo.InvariantCulture), color);
                view.ShowFloatingText(text, color);
                view.Flash(new Color(color, 0.5f), 0.25);
                Game.Instance.Audio.Play(sound, -4f, view.Visual.SoundPitch);
                if (e.Combatant == _hero && hpAfter > 0)
                {
                    _hud.Wound(0.4f);
                }

                SetUnitLabel(e.Combatant, hpAfter);
                return Wait(0.3);
            });
        }));
    }

    /// <summary>
    /// Option de développement « --demo-ground » : feu, glace et toiles autour des ennemis dès le
    /// premier tour, pour contrôler leur dessin sur une capture.
    /// </summary>
    private void DemoGround()
    {
        if (_session.Round > 1 || Array.IndexOf(OS.GetCmdlineUserArgs(), "--demo-ground") < 0)
        {
            return;
        }

        Combatant foe = _session.EnemiesOf(_hero).First();
        List<HexCoord> around = HexCoord.Range(foe.Position, 2).Where(c => c != foe.Position && _session.CanStand(c)).ToList();
        for (int i = 0; i < around.Count; i++)
        {
            _session.ChangeGround(around[i], (GroundKind)(1 + (i % (Enum.GetValues<GroundKind>().Length - 1))));
        }

        foreach (HexCoord cell in _session.Arena.Coords.Where(c => !_session.Arena.IsWalkable(c)).ToList())
        {
            _session.ChangeGround(cell, GroundKind.Ice);
        }

        _ = PlayPendingEvents();
    }

    /// <summary>Silhouettes des ennemis que la file aura déplacés.</summary>
    private void UpdateFoeGhosts()
    {
        foreach (Combatant foe in _session.Combatants.Where(c => c != _hero && c.IsActive))
        {
            HexCoord end = _plan?.Project(foe).Position ?? foe.Position;
            bool moved = Knows(foe) && end != foe.Position && _plan!.Project(foe).IsActive;
            if (!moved)
            {
                if (_foeGhosts.TryGetValue(foe, out UnitView? idle))
                {
                    idle.Visible = false;
                }

                continue;
            }

            if (!_foeGhosts.TryGetValue(foe, out UnitView? ghost))
            {
                ghost = UnitView.Create(_views[foe].Visual, "FoeGhost");
                _views[foe].GetParent().AddChild(ghost);
                ghost.MakeGhost(FoeGhostColor);
                _foeGhosts[foe] = ghost;
            }

            ghost.Visible = true;
            ghost.SnapTo(_grid.CellToWorld(end));
            ghost.FaceTowards(_grid.CellToWorld(_plan!.Ghost.Position));
        }
    }

    private void HideFoeGhosts()
    {
        foreach (UnitView ghost in _foeGhosts.Values)
        {
            ghost.Visible = false;
        }
    }

    private void ForgetTerrain()
    {
        foreach (UnitView ghost in _foeGhosts.Values)
        {
            ghost.QueueFree();
        }

        _foeGhosts.Clear();
        _ground?.QueueFree();
        _ground = null;
    }

    /// <summary>Cases que le feu gagnera, une fois la file jouée.</summary>
    private IEnumerable<(HexCoord Cell, Color Color)> FireHints(CombatSession view) => view.NextFires().Select(c => (c, NextFireColor));

    /// <summary>Ce que ferait ce rocher si on le renversait d'ici ; ses cases sont tracées au passage.</summary>
    private string? RockHint(CombatSession view, Combatant ghost, HexCoord rock, List<(HexCoord, Color)> hints)
    {
        bool tree = view.IsTree(rock);
        bool placed = view.IsWellPlaced(ghost.Position, rock);
        if (tree && !placed)
        {
            return view.TradeSpots.Any(s => s.Value.Anchor == rock) ? "Un arbre prêt à tomber : place-toi sur la case dorée pour l'abattre." : null;
        }

        if (rock.DistanceTo(ghost.Position) != 1)
        {
            return "Rocher : approche-toi pour le renverser.";
        }

        ToppleForecast roll = view.ForecastTopple(ghost.Position, rock);
        hints.AddRange(roll.Path.Select(c => (c, PushColor)));
        if (tree)
        {
            hints.AddRange(roll.Under.Select(u => (u.Position, TargetColor)));
            string crushed = roll.Under.Count == 0 ? "personne dessous, pour l'instant" : string.Join(", ", roll.Under.Select(u => $"{u.Name} : −{view.BoulderDamage(u)} PV"));
            return $"Abattre l'arbre : {view.Rules.ToppleCost} PD   ·   {crushed}";
        }

        string end = roll.Sinks ? "il coule" : roll.Struck is { } struck ? $"il écrase {struck.Name} : −{view.BoulderDamage(struck, placed)} PV" : "il se brise plus loin et ouvre le passage";
        if (roll.Struck is { } hit)
        {
            hints.Add((hit.Position, TargetColor));
        }

        return $"Renverser le rocher : {view.Rules.ToppleCost} PD   ·   {end}";
    }

    /// <summary>Le geste d'une arme qu'on sort, en un mot.</summary>
    private static string FlourishName(Flourish flourish) => flourish switch
    {
        Flourish.Guard => "EN GARDE",
        Flourish.Shove => "DU LARGE !",
        Flourish.LeapBack => "HORS DE PORTÉE",
        Flourish.Halt => "PAS UN GESTE",
        Flourish.Slip => "PIED LÉGER",
        _ => "L'ESPRIT CLAIR",
    };

    /// <summary>Ce qu'il fait, pour le bouton de changement d'arme.</summary>
    private static string FlourishText(Flourish flourish) => flourish switch
    {
        Flourish.Guard => $"+{Flourishes.GuardBlock} de parade",
        Flourish.Shove => "repousse d'une case l'ennemi collé à toi",
        Flourish.LeapBack => "un bond en arrière si un ennemi te colle",
        Flourish.Halt => $"−{Flourishes.HaltPoints} PD au plus proche, à {Flourishes.HaltReach} cases",
        Flourish.Slip => $"+{Flourishes.SlipSteps} pas ce tour-ci",
        _ => "écarte la prochaine carte de statut",
    };

    /// <summary>Un mot au-dessus d'un combattant, à son tour dans la file des animations.</summary>
    private void Say(Combatant who, string text, Color color) => _pending.Enqueue(() =>
    {
        _views[who].ShowFloatingText(text, color);
        return Task.CompletedTask;
    });

    /// <summary>Ce qu'une poussée prévue fera, en clair.</summary>
    private static string DescribePush(CombatantPushedEvent push) => push.End switch
    {
        PushEnd.Held => "trop lourd pour reculer",
        PushEnd.Wall => "projeté contre l'obstacle",
        PushEnd.Fighter => $"projeté contre {push.Struck!.Name}",
        PushEnd.Fall => "tombe de la butte",
        PushEnd.Water => "tombe à l'eau",
        _ => push.Path.Count > 0 ? $"recule de {push.Path.Count} case{(push.Path.Count > 1 ? "s" : string.Empty)}" : "ne recule pas",
    };
}
