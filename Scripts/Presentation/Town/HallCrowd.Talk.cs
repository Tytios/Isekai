using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Presentation.World;
using Isekai.Simulation.Town;

namespace Isekai.Presentation.Town;

/// <summary>
/// Ce qui se passe à table : chaque tablée joue les petites scènes de <see cref="TableTalk"/> (une
/// histoire, une dispute, une tournée…). Ici, on traduit chaque geste en animation, en regard et en bruit.
/// </summary>
public partial class HallCrowd
{
    /// <summary>Temps minimal entre deux éclats de rire sonores, toutes tables confondues.</summary>
    private const double LaughEvery = 4.5;

    /// <summary>Gestes qui se font chope en main.</summary>
    private static readonly HashSet<TalkMove> WithMug = new() { TalkMove.Drink, TalkMove.Cheers, TalkMove.Raise, TalkMove.Pound, TalkMove.Sway };

    /// <summary>Animation de chaque geste : sur un banc, puis sur un tabouret.</summary>
    private static readonly Dictionary<TalkMove, (string Bench, string Stool)> Clips = new()
    {
        [TalkMove.Speak] = ("Sit_Talk", "Stool_Talk"),
        [TalkMove.Explain] = ("Sit_Talk_B", "Stool_Talk_B"),
        [TalkMove.Tell] = ("Sit_Tell", "Stool_Talk_B"),
        [TalkMove.Insist] = ("Sit_Point", "Stool_Talk"),
        [TalkMove.Whisper] = ("Sit_Whisper", "Stool_Talk"),
        [TalkMove.Listen] = ("Sit_Listen", "Stool_Nod"),
        [TalkMove.Nod] = ("Sit_Nod", "Stool_Nod"),
        [TalkMove.Refuse] = ("Sit_No", "Stool_Shrug"),
        [TalkMove.Shrug] = ("Sit_Shrug", "Stool_Shrug"),
        [TalkMove.Laugh] = ("Sit_Laugh", "Stool_Laugh"),
        [TalkMove.LaughSlap] = ("Sit_Laugh_B", "Stool_Laugh"),
        [TalkMove.LaughBack] = ("Sit_Laugh_C", "Stool_Laugh"),
        [TalkMove.Cheers] = ("Sit_Cheers", "Stool_Cheers"),
        [TalkMove.Raise] = ("Sit_Toast", "Stool_Drink"),
        [TalkMove.Pound] = ("Sit_Pound", "Stool_Nod"),
        [TalkMove.Drink] = ("Sit_Drink", "Stool_Drink"),
        [TalkMove.Eat] = ("Sit_Eat", "Stool_Nod"),
        [TalkMove.Sway] = ("Sit_Sway", "Stool_Nod"),
        [TalkMove.Clap] = ("Sit_Clap", "Stool_Clap"),
        [TalkMove.Call] = ("Sit_Wave", "Stool_Talk"),
    };

    /// <summary>Une conversation : une table, ou des voisins de tabouret.</summary>
    private sealed class Circle
    {
        public required TableTalk Talk { get; init; }

        public TalkScene? Scene { get; set; }

        public double StartedAt { get; set; }

        public int Next { get; set; }

        /// <summary>Rien ne se dit avant ce moment (on applaudit, on vient de s'asseoir).</summary>
        public double NotBefore { get; set; }
    }

    private readonly Dictionary<int, Circle> _circles = new();

    /// <summary>
    /// Temps des conversations : celui des animations, et non celui de la salle, que l'option de
    /// développement « --rush » accélère.
    /// </summary>
    private double _talkTime;
    private double _laughAt;

    /// <summary>Scènes jouées depuis l'entrée, par sorte (sondes).</summary>
    public Dictionary<TalkKind, int> ScenesPlayed { get; } = new();

    /// <summary>Combien ont la tête tournée vers quelqu'un (sondes).</summary>
    public int Turned => _patrons.Count(p => p.Seated && Mathf.Abs(p.View.HeadYaw) > 0.15f);

    /// <summary>
    /// Une scène à jouer partout en même temps, chopes pleines, et le moment où figer l'image (captures d'écran).
    /// </summary>
    public (TalkKind Kind, double FreezeAt)? Forced { get; set; }

    /// <summary>Durée réelle de l'animation d'un geste, pour vérifier qu'elle suit la simulation.</summary>
    public float ClipSeconds(TalkMove move) => _patrons.FirstOrDefault()?.View.ActionLength(Clips[move].Bench) ?? 0f;

    public override void _Process(double delta)
    {
        // Les images lentes du chargement ne font pas sauter le début d'une scène.
        _talkTime += Math.Min(delta, 0.1);
        if (Forced is { } forced && _talkTime >= 2 + forced.FreezeAt)
        {
            Engine.TimeScale = 0;
        }

        foreach (IGrouping<int, Patron> table in _patrons.Where(p => p.Seated && !p.Going && p.Posture != "Sit_Doze").GroupBy(CircleOf).ToList())
        {
            Converse(table.Key, table.ToList());
        }
    }

    /// <summary>Avec qui l'on parle : sa table ; au bar, son voisin de tabouret.</summary>
    private int CircleOf(Patron patron)
    {
        if (patron.Kind != SeatKind.Stool)
        {
            return patron.TableIndex;
        }

        // Le premier tabouret occupé à portée de coude donne son nom à la paire.
        return _patrons.Where(p => p.Seated && p.Kind == SeatKind.Stool && p.Seat.DistanceTo(patron.Seat) < 1.1f).Min(p => p.TableIndex);
    }

    private void Converse(int key, List<Patron> patrons)
    {
        if (!_circles.TryGetValue(key, out Circle? circle))
        {
            // Les tables ne commencent pas toutes à parler à la même seconde.
            circle = _circles[key] = new Circle { Talk = new TableTalk(_random), NotBefore = Forced is null ? _talkTime + (_random.Next(2, 40) / 10.0) : 2 };
        }

        if (_talkTime < circle.NotBefore)
        {
            return;
        }

        if (circle.Scene is not { } scene || _talkTime >= circle.StartedAt + scene.Seconds)
        {
            Patron first = patrons[0];
            List<TalkGuest> guests = patrons.Select(p => new TalkGuest(p.Id, MugOf(p) is not null, HasFood(p))).ToList();
            scene = Plan(circle.Talk, guests, first);
            circle.Scene = scene;
            circle.StartedAt = _talkTime;
            circle.Next = 0;
            ScenesPlayed[scene.Kind] = ScenesPlayed.GetValueOrDefault(scene.Kind) + 1;
        }

        for (; circle.Next < scene.Beats.Count && circle.StartedAt + scene.Beats[circle.Next].At <= _talkTime; circle.Next++)
        {
            TalkBeat beat = scene.Beats[circle.Next];
            if (patrons.FirstOrDefault(p => p.Id == beat.Who) is { } patron)
            {
                Node3D? toward = beat.Toward == TableTalk.Bard ? _hall.Bard.View : patrons.FirstOrDefault(p => p.Id == beat.Toward)?.View;
                Act(patron, beat.Move, toward);
            }
        }
    }

    private TalkScene Plan(TableTalk talk, List<TalkGuest> guests, Patron first)
    {
        TalkScene scene = talk.Next(guests, _hall.Bard.IsPlaying && first.Kind != SeatKind.Corner, first.Sombre);
        if (Forced is not { } forced)
        {
            return scene;
        }

        foreach (Patron patron in _patrons.Where(p => p.Seated && p.TableIndex == first.TableIndex))
        {
            PutDish(patron.TableIndex, patron.Index, Dish.Mug, quiet: true);
        }

        guests = guests.Select(g => g with { HasMug = true }).ToList();
        for (int i = 0; scene.Kind != forced.Kind && i < 60; i++)
        {
            scene = talk.Next(guests, _hall.Bard.IsPlaying, first.Sombre);
        }

        return scene;
    }

    /// <summary>A-t-il de quoi boire ?</summary>
    private Node3D? MugOf(Patron patron) => _dishes.TryGetValue((patron.TableIndex, patron.Index), out var d) && d is { Dish: Dish.Mug, Empty: false } ? d.Node : null;

    private bool HasFood(Patron patron) => _dishes.TryGetValue((patron.TableIndex, patron.Index), out var d) && d is { Dish: Dish.Stew or Dish.Meal, Empty: false };

    /// <summary>Joue le geste, tourné vers quelqu'un ; pour boire ou trinquer, la chope passe de la table à la main.</summary>
    private async void Act(Patron patron, TalkMove move, Node3D? toward)
    {
        if (!IsInstanceValid(patron.View) || !patron.Seated)
        {
            return;
        }

        PutBack(patron);
        int gesture = ++patron.Gestures;
        bool stool = patron.Kind == SeatKind.Stool;
        string clip = stool ? Clips[move].Stool : Clips[move].Bench;
        patron.View.Gaze = toward;
        patron.BusyUntil = _talkTime + TableTalk.Seconds[move];
        if (WithMug.Contains(move) && clip != "Stool_Nod" && MugOf(patron) is { } mug)
        {
            mug.Visible = false;
            patron.Holding = true;
            patron.View.Hold(_hall.Mug);
        }

        Sound(patron, move, gesture);
        await patron.View.PlayAction(clip, 0.96f);
        if (IsInstanceValid(patron.View) && patron.Gestures == gesture)
        {
            PutBack(patron);
        }
    }

    /// <summary>Repose la chope (pleine, ou vidée entre-temps).</summary>
    private void PutBack(Patron patron)
    {
        if (!patron.Holding)
        {
            return;
        }

        patron.Holding = false;
        patron.View.Hold(null);
        if (_dishes.TryGetValue((patron.TableIndex, patron.Index), out var dish))
        {
            dish.Node.Visible = true;
        }
    }

    /// <summary>Le bruit du geste, au moment où la main arrive (mêmes instants que dans <c>poses.py</c>).</summary>
    private void Sound(Patron patron, TalkMove move, int gesture)
    {
        Vector3 at = _hall.Seating[patron.TableIndex].DishAt(patron.Index);
        double length = TableTalk.Seconds[move];
        void Hit(double when, Sfx sound, float gain, float pitch) => Later(when * length, () =>
        {
            // Un geste interrompu ne fait pas de bruit.
            if (patron.Gestures == gesture)
            {
                Game.Instance.Audio.PlayAt(sound, at, gain, pitch);
            }
        });

        switch (move)
        {
            case TalkMove.Cheers when patron.Holding:
                Hit(0.115, Sfx.MugDown, 4f, 0.80f);
                Hit(0.30, Sfx.Glass, -9f, 0.95f);
                Hit(0.96, Sfx.MugDown, -5f, 1f);
                break;
            case TalkMove.Pound when patron.Holding:
                Hit(0.27, Sfx.MugDown, 6f, 0.75f);
                Hit(0.55, Sfx.MugDown, 7f, 0.72f);
                break;
            case TalkMove.Drink:
                Hit(0.92, Sfx.MugDown, -7f, 1.05f);
                break;
            case TalkMove.Insist:
                Hit(0.54, Sfx.MugDown, -4f, 1.3f);
                Hit(0.67, Sfx.MugDown, -4f, 1.3f);
                break;
            case TalkMove.LaughSlap when patron.Kind != SeatKind.Stool:
                foreach (double slap in new[] { 0.24, 0.39, 0.54 })
                {
                    Hit(slap, Sfx.MugDown, 0f, 0.62f);
                }

                break;
        }

        if (move is TalkMove.Laugh or TalkMove.LaughSlap or TalkMove.LaughBack && _talkTime >= _laughAt)
        {
            _laughAt = _talkTime + LaughEvery;
            Hit(0.08, Sfx.Laugh, 0f, 0.92f + (_random.Next(0, 17) / 100f));
        }
    }

    /// <summary>La serveuse arrive : on la regarde, on hoche la tête.</summary>
    /// <param name="table">Table servie.</param>
    /// <param name="seat">Place servie (−1 : elle parle à toute la table).</param>
    /// <param name="waitress">Qui est là.</param>
    public void Greet(int table, int seat, UnitView waitress)
    {
        foreach (Patron patron in _patrons.Where(p => p.Seated && p.TableIndex == table && (seat < 0 || p.Index == seat) && p.Posture != "Sit_Doze").ToList())
        {
            if (patron.BusyUntil <= _talkTime || seat < 0)
            {
                TalkMove move = seat >= 0 || patron.Sombre ? TalkMove.Nod : _random.Next(0, 4) switch { 0 => TalkMove.Speak, 1 => TalkMove.Laugh, _ => TalkMove.Nod };
                Act(patron, move, waitress);
            }
        }

        if (seat < 0 && _circles.TryGetValue(table, out Circle? circle))
        {
            circle.Scene = null;
            circle.NotBefore = _talkTime + 5;
        }
    }

    /// <summary>Tables où quelqu'un est assis et a envie de parler (la tournée des serveuses).</summary>
    public IReadOnlyList<int> LivelyTables => _patrons.Where(p => p.Seated && !p.Going && !p.Sombre && p.Kind == SeatKind.Table).Select(p => p.TableIndex).Distinct().ToList();

    /// <summary>Le barde a fini son air : la salle se tourne vers lui et applaudit.</summary>
    public void Applaud()
    {
        int clapping = 0;
        foreach (Patron patron in _patrons.Where(p => p.Seated && !p.Going && !p.Sombre && p.Posture != "Sit_Doze" && _random.Next(0, 100) < 70).ToList())
        {
            clapping++;
            TalkMove move = MugOf(patron) is not null && _random.Next(0, 100) < 30 ? TalkMove.Pound : TalkMove.Clap;
            Later(_random.Next(3, 14) / 10.0, () => Act(patron, move, _hall.Bard.View));
            if (_circles.TryGetValue(CircleOf(patron), out Circle? circle))
            {
                circle.Scene = null;
                circle.NotBefore = _talkTime + 4.8;
            }
        }

        if (clapping > 0)
        {
            Later(0.4, () => Game.Instance.Audio.PlayAt(Sfx.Applause, _hall.GlobalPosition + Vector3.Up, Mathf.Lerp(-14f, -2f, Mathf.Clamp(clapping / 14f, 0f, 1f))));
        }
    }

    /// <summary>Fait quelque chose un peu plus tard, si le héros est encore dans la salle.</summary>
    private void Later(double seconds, Action action) => GetTree().CreateTimer(Math.Max(0.01, seconds)).Timeout += () =>
    {
        if (IsInstanceValid(this) && _patrons.Count > 0)
        {
            action();
        }
    };
}
