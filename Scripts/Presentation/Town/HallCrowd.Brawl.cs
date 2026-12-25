using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.World;
using Isekai.Simulation.Town;

namespace Isekai.Presentation.Town;

/// <summary>
/// Les bagarres : quelqu'un se lève, bouscule son voisin, le ton monte, deux ou trois coups partent, le
/// tenancier s'en mêle, on se serre la main, et c'est la tournée générale. Le déroulé vient de
/// <see cref="TavernBrawl"/> ; ici, on choisit les deux voisins, la place libre, et on joue la scène.
/// </summary>
/// <remarks>Pendant ce temps les allées et venues attendent (<see cref="HallLife.Postpone"/>).</remarks>
public partial class HallCrowd
{
    /// <summary>De centre à centre : à portée de poing, et de poignée de main.</summary>
    private const float Reach = 0.86f;

    /// <summary>Patience maximale : les serveuses n'ont pas fini, on trinque quand même.</summary>
    private const double RoundPatience = 75;

    private TavernBrawl _brawl = null!;
    private Fight? _fight;

    private sealed class Fight
    {
        public required IReadOnlyList<BrawlBeat> Beats { get; init; }

        public required Patron[] Fighters { get; init; }

        /// <summary>Où chacun se bat, dans un coin dégagé.</summary>
        public required Vector3[] Spots { get; init; }

        public Vector3 Middle => (Spots[0] + Spots[1]) / 2f;

        /// <summary>Début du premier temps fort (temps des conversations) ; infini tant que le maladroit approche.</summary>
        public double StartedAt { get; set; } = double.PositiveInfinity;

        public int Next { get; set; }

        public UnitView? Keeper { get; set; }

        /// <summary>La salle regarde, et ne parle plus d'autre chose.</summary>
        public bool Watched { get; set; }

        public double NextCheer { get; set; }

        /// <summary>Tournée offerte à ce moment-là (temps des conversations).</summary>
        public double? RoundAt { get; set; }

        public bool ToastDone { get; set; }
    }

    /// <summary>Bagarres vues jusqu'à la tournée générale (sondes).</summary>
    public int RoundsOffered { get; private set; }

    public bool IsBrawling => _fight is not null;

    /// <summary>Où en est la bagarre, en clair (sondes).</summary>
    public string BrawlState => _fight is not { } f ? "personne ne se bat"
        : $"temps {_talkTime - f.StartedAt:0.0}, étape {f.Next}/{f.Beats.Count}, tournée {f.RoundAt - f.StartedAt:0.0}, assis {string.Join('/', f.Fighters.Select(p => p.Seated))}, service {Service.Pending}";

    /// <summary>Ceux qui se battent, debout (sondes).</summary>
    public IReadOnlyList<UnitView> Fighters => _fight?.Fighters.Select(f => f.View).ToList() ?? new List<UnitView>();

    /// <summary>Outil de développement : la bagarre éclate sans attendre ; l'image se fige à tel instant (secondes).</summary>
    public double? ForcedBrawl { get; set; }

    /// <summary>Une bagarre est-elle en cours, ou commence-t-elle ? Si oui, personne n'arrive ni ne part.</summary>
    private bool BrawlTick(double now, double hour, double passed)
    {
        if (_fight is null && (ForcedBrawl is not null ? _talkTime > 2 && RoundsOffered == 0 : _brawl.IsDue(now, hour, Seated)))
        {
            StartBrawl(now);
        }

        if (_fight is null)
        {
            return false;
        }

        _life!.Postpone(passed);
        // On continue pourtant de boire : les chopes se vident.
        foreach ((int table, int seat, Dish dish) in Service.Emptied(now))
        {
            PutDish(table, seat, dish, quiet: true, empty: true);
        }

        return true;
    }

    /// <summary>Provoque une bagarre tout de suite (sondes).</summary>
    public bool Provoke()
    {
        if (_fight is null)
        {
            StartBrawl(Now);
        }

        return _fight is not null;
    }

    private void StartBrawl(double now)
    {
        // Des gens assis, dont tout le groupe est attablé, et qui ne pleurent personne.
        List<Patron> calm = _patrons.Where(p => p.Seated && !p.Going && !p.Sombre && p.Kind == SeatKind.Table && p.Posture != "Sit_Doze"
            && _patrons.Where(o => o.Group == p.Group).All(o => o.Seated)).ToList();
        // Deux voisins de tables différentes, dos à dos ou coude à coude, et de quoi s'expliquer pas loin.
        foreach ((Patron clumsy, Patron bumped) in calm.SelectMany(a => calm.Where(b => b.Group != a.Group).Select(b => (a, b))).OrderBy(p => p.a.Seat.DistanceTo(p.b.Seat) + (_random.Next(0, 100) / 100.0)).Take(12))
        {
            if (Arena((clumsy.Seat + bumped.Seat) / 2f) is not { } spots)
            {
                continue;
            }

            if (spots[0].DistanceTo(clumsy.Seat) + spots[1].DistanceTo(bumped.Seat) > spots[1].DistanceTo(clumsy.Seat) + spots[0].DistanceTo(bumped.Seat))
            {
                Array.Reverse(spots);
            }

            _fight = new Fight { Beats = _brawl.Start(now), Fighters = new[] { clumsy, bumped }, Spots = spots };
            Approach(_fight);
            return;
        }

        // Pas la place : on réessaiera plus tard.
        _brawl.Settle(now);
    }

    /// <summary>Deux places face à face, loin des tables et de la porte, le plus près possible.</summary>
    private Vector3[]? Arena(Vector3 near)
    {
        bool Clear(Vector3 at) => _hall.InRoom(at) && _hall.Navigator.Obstacles.All(o => o.Distance(_hall.Flat(at)) > 0.30f)
            && Others().All(o => o.DistanceTo(at) > 0.9f) && at.DistanceTo(_hall.PlacePosition("door")) > 1.6f;
        for (float away = 0f; away < 5f; away += 0.3f)
        {
            for (int k = 0; k < 12; k++)
            {
                Vector3 middle = near + (new Vector3(Mathf.Cos(k * Mathf.Tau / 12f), 0f, Mathf.Sin(k * Mathf.Tau / 12f)) * away);
                foreach (Vector3 along in new[] { Vector3.Right, Vector3.Back })
                {
                    Vector3 half = along * (Reach / 2f);
                    if (Clear(middle) && Clear(middle + half) && Clear(middle - half) && Clear(middle + (half * 1.7f)) && Clear(middle - (half * 1.7f)))
                    {
                        return new[] { middle + half, middle - half };
                    }
                }
            }
        }

        return null;
    }

    /// <summary>Le maladroit se lève « juste pour aller chercher quelque chose » et passe derrière son voisin.</summary>
    private async void Approach(Fight fight)
    {
        Patron clumsy = fight.Fighters[TavernBrawl.Clumsy];
        Patron bumped = fight.Fighters[TavernBrawl.Bumped];
        Rise(clumsy);
        Vector3 behind = bumped.Seat + ((bumped.Seat - bumped.Table) with { Y = 0f }).Normalized() * 0.42f;
        await clumsy.View.MoveAlong(_hall.PathBetween(clumsy.View.GlobalPosition, behind), WalkSpeed * 0.8f);
        if (_fight == fight)
        {
            fight.StartedAt = _talkTime;
        }
    }

    /// <summary>Se lève en laissant ses affaires sur la table : il compte revenir.</summary>
    private void Rise(Patron patron)
    {
        PutBack(patron);
        patron.Seated = false;
        patron.Gestures++;
        patron.View.Gaze = null;
        patron.View.Posture = null;
    }

    private void BrawlFrame()
    {
        if (_fight is not { } fight)
        {
            return;
        }

        double elapsed = _talkTime - fight.StartedAt;
        if (ForcedBrawl is { } freezeAt && elapsed >= freezeAt)
        {
            Engine.TimeScale = 0;
        }

        for (; fight.Next < fight.Beats.Count && elapsed >= fight.Beats[fight.Next].At; fight.Next++)
        {
            Play(fight, fight.Beats[fight.Next]);
        }

        if (fight.Watched)
        {
            Watch(fight);
        }

        if (fight.RoundAt is { } offered && !fight.ToastDone && fight.Fighters.All(f => f.Seated)
            && _talkTime > offered + 4 && (!Service.Pending || _talkTime > offered + RoundPatience))
        {
            fight.ToastDone = true;
            Toast();
            RoundsOffered++;
            _fight = null;
        }
    }

    private void Play(Fight fight, BrawlBeat beat)
    {
        BrawlLinesResource? lines = _hall.Ware.Brawl;
        AudioService audio = Game.Instance.Audio;
        Patron? actor = beat.Who == TavernBrawl.Keeper ? null : fight.Fighters[beat.Who];
        Patron? other = beat.Who == TavernBrawl.Keeper ? null : fight.Fighters[1 - beat.Who];
        switch (beat.Move)
        {
            case BrawlMove.Bump:
                actor!.View.FaceTowards(other!.Seat);
                _ = actor.View.PlayAction("Hit_B", 0.8f);
                Act(other, TalkMove.LaughSlap, null);
                Spill(other);
                audio.PlayAt(Sfx.Glass, other.Seat + Vector3.Up, 2f, 0.85f);
                audio.PlayAt(Sfx.MugDown, other.Seat + Vector3.Up, 4f, 0.7f);
                break;
            case BrawlMove.StandUp:
                Rise(actor!);
                fight.Watched = true;
                _ = StepTo(actor!, fight.Spots[beat.Who], fight.Middle);
                _ = StepTo(other!, fight.Spots[1 - beat.Who], fight.Middle);
                break;
            case BrawlMove.Shout:
                actor!.View.FaceTowards(other!.View.GlobalPosition);
                _ = actor.View.PlayAction("Brawl_Shout", 0.96f);
                Say(actor.View, beat.Who == TavernBrawl.Bumped ? lines?.Bumped : lines?.Clumsy);
                if (beat.Who == TavernBrawl.Clumsy)
                {
                    FetchKeeper(fight);
                }

                break;
            case BrawlMove.Shove:
                Strike(actor!, other!, "Brawl_Shove", 0.44, blocked: false, Sfx.BodySlime);
                break;
            case BrawlMove.Punch:
                Strike(actor!, other!, _random.Next(0, 2) == 0 ? "Melee_Unarmed_Attack_Punch_A" : "Punch_Hook", 0.5, beat.Blocked, Sfx.Hit);
                break;
            case BrawlMove.Kick:
                Strike(actor!, other!, "Melee_Unarmed_Attack_Kick", 0.5, beat.Blocked, Sfx.Heavy);
                break;
            case BrawlMove.Part:
                if (fight.Keeper is { } keeper)
                {
                    keeper.FaceTowards(fight.Middle);
                    _ = keeper.PlayAction("Brawl_Part", 0.96f);
                    Say(keeper, lines?.Keeper);
                }

                FightOver?.Invoke(TavernBrawl.Winner(fight.Beats));
                break;
            case BrawlMove.Calm:
                fight.Watched = false;
                _ = actor!.View.PlayAction("Brawl_Calm", 0.96f);
                if (beat.Who == TavernBrawl.Clumsy)
                {
                    Say(actor.View, lines?.Sorry);
                }

                break;
            case BrawlMove.Shake:
                actor!.View.FaceTowards(other!.View.GlobalPosition);
                _ = actor.View.PlayAction("Brawl_Shake", 0.96f);
                break;
            case BrawlMove.Round:
                OfferRound(fight, lines);
                break;
        }
    }

    /// <summary>Sa chope s'est renversée : il faudra lui en porter une autre.</summary>
    private void Spill(Patron patron)
    {
        if (MugOf(patron) is not null)
        {
            Service.Spilled(patron.TableIndex, patron.Index, Now);
            PutDish(patron.TableIndex, patron.Index, Dish.Mug, quiet: true, empty: true);
        }
    }

    private async Task StepTo(Patron patron, Vector3 spot, Vector3 facing)
    {
        await patron.View.MoveAlong(_hall.PathBetween(patron.View.GlobalPosition, spot), WalkSpeed);
        if (IsInstanceValid(patron.View))
        {
            patron.View.FaceTowards(facing);
        }
    }

    /// <summary>Le coup part ; il touche (ou se fait parer) au bon instant de l'animation.</summary>
    private void Strike(Patron from, Patron to, string clip, double at, bool blocked, Sfx sound)
    {
        from.View.FaceTowards(to.View.GlobalPosition);
        to.View.FaceTowards(from.View.GlobalPosition);
        _ = from.View.PlayAction(clip, 0.96f);
        Game.Instance.Audio.PlayAt(Sfx.SwingLight, from.View.GlobalPosition + Vector3.Up, -6f, 0.9f);
        double when = from.View.ActionLength(clip) * at;
        if (blocked)
        {
            Later(when * 0.4, () => _ = to.View.PlayAction("Melee_Block", 0.96f));
        }

        Later(when, () =>
        {
            Game.Instance.Audio.PlayAt(blocked ? Sfx.Block : sound, to.View.GlobalPosition + Vector3.Up, blocked ? -8f : -2f, 0.95f);
            if (!blocked)
            {
                _ = to.View.PlayAction(_random.Next(0, 3) switch { 0 => "Hit_A", 1 => "Hit_B", _ => "Hit_C" }, 0.96f);
            }
        });
    }

    /// <summary>Le tenancier pose son torchon et vient, en prenant son temps. Il en a vu d'autres.</summary>
    private async void FetchKeeper(Fight fight)
    {
        if (_hall.Staff.CallKeeper() is not { } keeper)
        {
            return;
        }

        fight.Keeper = keeper;
        // À côté d'eux, d'où il écarte les bras.
        Vector3 side = (fight.Spots[0] - fight.Spots[1]).Cross(Vector3.Up).Normalized() * 0.95f;
        Vector3 spot = new[] { fight.Middle + side, fight.Middle - side }
            .OrderBy(s => _hall.Navigator.Obstacles.Any(o => o.Distance(_hall.Flat(s)) < 0.2f) || !_hall.InRoom(s) ? 100f : s.DistanceTo(keeper.GlobalPosition)).First();
        await keeper.MoveAlong(_hall.PathAroundBar(keeper.GlobalPosition, spot), WalkSpeed * 1.25f);
        if (IsInstanceValid(keeper) && _fight == fight)
        {
            keeper.FaceTowards(fight.Middle);
        }
    }

    /// <summary>Toute la salle regarde ; de temps en temps, quelqu'un encourage, chope en l'air s'il en a une.</summary>
    private void Watch(Fight fight)
    {
        foreach (Circle circle in _circles.Values)
        {
            circle.Scene = null;
            circle.NotBefore = _talkTime + 2.5;
        }

        if (_talkTime < fight.NextCheer)
        {
            return;
        }

        fight.NextCheer = _talkTime + 0.45;
        List<Patron> idle = _patrons.Where(p => p.Seated && !p.Going && p.Posture != "Sit_Doze" && p.BusyUntil <= _talkTime).ToList();
        if (idle.Count == 0)
        {
            return;
        }

        Patron one = idle[_random.Next(0, idle.Count)];
        Node3D at = fight.Fighters[_random.Next(0, 2)].View;
        TalkMove[] ways = one.Sombre ? new[] { TalkMove.Refuse, TalkMove.Listen }
            : MugOf(one) is not null ? new[] { TalkMove.Pound, TalkMove.Raise, TalkMove.LaughBack, TalkMove.Call }
            : new[] { TalkMove.Clap, TalkMove.Call, TalkMove.LaughSlap, TalkMove.Insist };
        Act(one, ways[_random.Next(0, ways.Length)], at);
    }

    /// <summary>« Tournée générale ! » : chacun se rassoit, les serveuses courent, une chope pleine pour tous.</summary>
    private void OfferRound(Fight fight, BrawlLinesResource? lines)
    {
        UnitView herald = fight.Keeper ?? fight.Fighters[TavernBrawl.Clumsy].View;
        herald.FaceTowards(_hall.GlobalPosition);
        _ = herald.PlayAction("Brawl_Round", 0.96f);
        Say(herald, lines?.Round);
        fight.RoundAt = _talkTime;
        foreach (Patron patron in _patrons.Where(p => p.Seated && !p.Going && !p.Sombre && p.Posture != "Sit_Doze" && _random.Next(0, 100) < 75).ToList())
        {
            TalkMove joy = MugOf(patron) is not null ? TalkMove.Raise : TalkMove.Clap;
            Later(0.5 + (_random.Next(0, 9) / 10.0), () => Act(patron, joy, herald));
        }

        Later(0.6, () => Game.Instance.Audio.PlayAt(Sfx.Applause, herald.GlobalPosition + Vector3.Up, -3f, 1.05f));
        Service.Round(Now);
        // Au bar, on est servi de la main à la main.
        foreach (Patron patron in _patrons.Where(p => p.Seated && p.Kind == SeatKind.Stool && MugOf(p) is null).ToList())
        {
            PutDish(patron.TableIndex, patron.Index, Dish.Mug);
        }

        foreach (Patron fighter in fight.Fighters)
        {
            Later(1.8, () => SitAgain(fighter));
        }

        Later(3.4, _hall.Staff.ReleaseKeeper);
    }

    private async void SitAgain(Patron patron)
    {
        await patron.View.MoveAlong(_hall.PathBetween(patron.View.GlobalPosition, patron.Seat), WalkSpeed);
        if (!_patrons.Contains(patron) || !IsInstanceValid(patron.View))
        {
            return;
        }

        patron.View.FaceTowards(patron.Table);
        patron.View.Posture = patron.Posture;
        patron.Seated = true;
    }

    /// <summary>Tout le monde trinque, d'un seul élan.</summary>
    private void Toast()
    {
        foreach (Circle circle in _circles.Values)
        {
            circle.Scene = null;
            circle.NotBefore = _talkTime + 5.5;
        }

        foreach (Patron patron in _patrons.Where(p => p.Seated && !p.Going && p.Posture != "Sit_Doze").ToList())
        {
            TalkMove move = MugOf(patron) is null ? (patron.Sombre ? TalkMove.Nod : TalkMove.Clap) : patron.Sombre ? TalkMove.Raise : TalkMove.Cheers;
            Later(_random.Next(0, 4) / 10.0, () => Act(patron, move, null));
        }
    }

    private void Say(UnitView view, string[]? lines)
    {
        if (lines is { Length: > 0 })
        {
            view.Say(lines[_random.Next(0, lines.Length)]);
        }
    }
}
