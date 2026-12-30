using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Living;
using Isekai.Simulation.Network;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Town;
using Isekai.Simulation.World;
using Vec2 = System.Numerics.Vector2;

namespace Isekai.Presentation.World;

/// <summary>
/// Descendre à deux dans un donjon ou un repaire (demande de l'auteur du 25/12/2026).
/// </summary>
/// <remarks>
/// <para>
/// L'hôte donne l'adresse du souterrain (<see cref="DenAddress"/>) ; l'invité creuse les mêmes salles à partir de la même
/// graine, et y marche librement. Tout ce qui se décide reste chez l'hôte : ce que voient les gardes, qui donne l'alarme,
/// les combats, le coffre. L'invité reçoit dix fois par seconde où est chacun.
/// </para>
/// <para>
/// Sous terre, un combat est toujours à deux, où que soit l'autre : la discrétion de chacun engage les deux.
/// </para>
/// </remarks>
public partial class WorldController
{
    /// <summary>Les membres du groupe rencontré en bas n'ont pas d'identifiant réseau à eux : on en fait un.</summary>
    private const int CrewNetIds = 1_000_000;

    /// <summary>Hôte : l'adresse du souterrain où il se trouve.</summary>
    private DescentMessage? _descentHere;

    /// <summary>Hôte : l'invité, s'il est en bas aussi.</summary>
    private Delver? _delver;

    /// <summary>Invité : où l'hôte est descendu (<c>null</c> : il est en surface).</summary>
    private DescentMessage? _hostBelow;

    /// <summary>Invité : un combat est en cours, on ne marche plus.</summary>
    private bool _fightBelow;

    /// <summary>Invité : l'hôte a dit que la voie était libre.</summary>
    private bool _wayOpen;
    private double _nextDelverAt;
    private double _nextGuestGateAt;
    private readonly Dictionary<int, Shade> _shades = new();

    /// <summary>L'autre héros, vu par l'hôte.</summary>
    private sealed class Delver
    {
        public required WorldParty Party { get; init; }

        public Vec2 At { get; set; }

        public float Yaw { get; set; }

        public HeroPace Pace { get; set; } = HeroPace.Still;
    }

    /// <summary>Quelqu'un que l'invité voit sous terre ; ce que fait un garde vient de l'hôte.</summary>
    private sealed record Shade(UnitView View, WorldMonster? Guard)
    {
        public required DenFigure Figure { get; set; }
    }

    private bool IsBelow(WorldParty party) => _delver?.Party == party;

    // ───────────────────────────── Hôte ─────────────────────────────

    /// <summary>L'hôte est descendu : l'invité peut le suivre.</summary>
    private void AnnounceDescent(DenAddress den, string place, HexCoord cell)
    {
        _descentHere = new DescentMessage(den, place, Hero.Name, cell.Q, cell.R);
        TellGuest(_descentHere);
    }

    private void TellGuest(NetMessage message)
    {
        if (_role == NetRole.Host && _parties.FirstOrDefault(p => p.RemotePeer is not null) is { RemotePeer: { } peer })
        {
            Game.Instance.Net.Send(peer, message);
        }
    }

    private void OnFollow(long peer, FollowMessage follow)
    {
        if (_parties.FirstOrDefault(p => p.RemotePeer == peer) is not { } guest)
        {
            return;
        }

        if (!follow.Below)
        {
            GuestSurfaces(guest, guest.Cell);
            return;
        }

        if (_den is not { } den || _descentHere is not { } here || !CoopRules.CanFollow(new HexCoord(follow.Q, follow.R), new HexCoord(here.Q, here.R)))
        {
            // Remonté entre-temps : l'invité n'a plus personne à suivre.
            Game.Instance.Net.Send(peer, new DescentMessage(null));
            return;
        }

        if (guest.Busy)
        {
            Game.Instance.Net.Send(peer, new NoticeMessage("UN INSTANT", "On ne descend pas au milieu d'un combat."));
            return;
        }

        guest.Cell = new HexCoord(follow.Q, follow.R);
        Game.Instance.Net.Send(peer, new FollowMessage(true));
        _delver = new Delver { Party = guest, At = den.Plan.Entrance };
        // Occupé pour tout ce qui se passe là-haut.
        guest.Busy = true;
        UnitView view = guest.Members[0].View;
        view.SnapTo(den.At(den.Plan.Entrance));
        view.FaceNow(den.At(Vec2.Zero));
        view.Visible = _combat is null;
        _toasts.Show(null, $"{guest.Data.Name} descend avec toi.");
        Log.Info(LogCategory, $"{guest.Data.Name} descend à son tour.");
    }

    private void OnDelverMoved(long peer, DelverMessage message)
    {
        if (_delver is not { } delver || delver.Party.RemotePeer != peer || _den is not { } den || delver.Party.Members.Count == 0)
        {
            return;
        }

        if (_combat is not null)
        {
            // Pendant le combat, ses points de vie sont ceux du combat.
            return;
        }

        // Il marche avec les mêmes murs que nous ; un point hors du plan ne compte pas.
        var at = new Vec2(message.X, message.Y);
        delver.At = den.Plan.IsWalkable(at) ? at : delver.At;
        delver.Yaw = message.Yaw;
        delver.Pace = message.Pace;
        PartyMember member = delver.Party.Members[0];
        member.Hp = System.Math.Clamp(message.Hp, 1, member.Data.MaxHp);
        member.View.Sneaking = message.Pace is HeroPace.Crouching or HeroPace.Hiding;
    }

    /// <summary>L'invité frappe : l'hôte vérifie qu'il est à portée, et le combat commence pour les deux.</summary>
    private void OnStrike(long peer, int target)
    {
        if (_delver is null)
        {
            OnSurfaceStrike(peer, target);
            return;
        }

        if (_delver is not { } delver || delver.Party.RemotePeer != peer || _den is not { } den || _combat is not null || _changingRoom)
        {
            return;
        }

        WorldMonster? man = _guards.Select(g => g.Man).FirstOrDefault(m => m.NetId == target);
        if (man is null || Flat2(man.View.GlobalPosition - den.At(delver.At)).Length() > CoopRules.StrikeReach)
        {
            return;
        }

        if (MenuOpen)
        {
            TellGuest(new NoticeMessage("UN INSTANT", $"{Hero.Name} a encore les mains dans ses affaires."));
            return;
        }

        bool surprise = !man.Awareness.Alerted;
        _denAlarm = null;
        Log.Info(LogCategory, $"{delver.Party.Data.Name} frappe {man.DisplayName}.");
        FightRoom(man, surprise, delver.Pace);
    }

    /// <summary>L'invité est remonté, ou l'hôte remonte avec lui.</summary>
    private void GuestSurfaces(WorldParty guest, HexCoord cell)
    {
        if (!IsBelow(guest))
        {
            return;
        }

        _delver = null;
        guest.Cell = cell;
        guest.Busy = false;
        foreach (PartyMember member in guest.Members)
        {
            member.View.Sneaking = false;
            member.View.SnapTo(Grid.OnGround(Grid.CellToWorld(cell) + member.Offset));
            member.View.PlayIdle();
        }

        RefreshWorldLifeVisibility();
        Log.Info(LogCategory, $"{guest.Data.Name} est remonté.");
    }

    /// <summary>L'hôte sort : plus personne ne reste en bas.</summary>
    private void BringGuestUp()
    {
        if (_delver is { } delver)
        {
            GuestSurfaces(delver.Party, delver.Party.Cell);
        }

        _descentHere = null;
        if (!_changingFloor)
        {
            // D'un étage à l'autre, la nouvelle adresse suit aussitôt : l'ami descend, il ne remonte pas.
            TellGuest(new DescentMessage(null));
        }
    }

    /// <summary>L'autre héros glisse vers son dernier point connu.</summary>
    private void WalkDelver(DenView den, float delta)
    {
        if (_delver is { } delver && delver.Party.Members.Count > 0)
        {
            Glide(delver.Party.Members[0].View, den.At(delver.At), delver.Yaw, delta);
        }
    }

    /// <summary>Entre deux messages, on avance sans à-coup ; trop loin, on saute.</summary>
    private static void Glide(UnitView view, Vector3 to, float yaw, float delta)
    {
        Vector3 gap = (to - view.GlobalPosition) with { Y = 0f };
        float distance = gap.Length();
        if (distance > 6f)
        {
            view.SnapTo(to);
        }
        else if (distance > 0.03f)
        {
            view.GlobalPosition += gap * Mathf.Min(1f, delta * 9f);
        }

        view.FaceTowards(view.GlobalPosition + new Vector3(Mathf.Sin(yaw), 0f, Mathf.Cos(yaw)));
    }

    /// <summary>Ceux que les gardes peuvent remarquer : le héros, et l'autre s'il est là.</summary>
    private IEnumerable<(Vector3 At, HeroPace Pace)> Intruders(DenView den)
    {
        yield return (_heroView.GlobalPosition, Pace);
        if (_delver is { } delver)
        {
            yield return (den.At(delver.At), delver.Pace);
        }
    }

    private DenSnapshotMessage DenSnapshot(DenView den)
    {
        DenFigure Figure(int id, NetEntityKind kind, string type, string name, int level, UnitView view)
        {
            Vec2 at = den.On(view.GlobalPosition);
            return new DenFigure(id, kind, type, name, at.X, at.Y, view.Rotation.Y, level, view.Posture);
        }

        var figures = new List<DenFigure>();
        // Pendant un combat, chacun est sur l'autre carte : ce que voit l'invité reste figé.
        if (_combat is null)
        {
            figures.Add(Figure(HostHeroNetId, NetEntityKind.Hero, "hero", Hero.Name, _progress.Level, _heroView) with { Sneaking = _crouching });
            figures.AddRange(_guards.Select(g => Figure(g.Man.NetId, NetEntityKind.Monster, g.Man.Data.Id, g.Man.DisplayName, g.Man.Level, g.Man.View) with
            {
                Wary = g.Man.Awareness.Level,
                Alerted = g.Man.Awareness.Alerted,
                Asleep = g.Post.Task == DenTask.Doze,
            }));
            if (_crew is { } crew)
            {
                figures.AddRange(crew.Members.Select((m, i) => Figure(CrewNetIds + i, NetEntityKind.Party, m.Data.Id, m.Data.Name, m.Data.Level, m.View)));
            }

            if (_stray is { } stray)
            {
                figures.Add(Figure(StrayNetId, NetEntityKind.Party, stray.Data.Id, "Quelqu'un de blessé", 1, stray.View));
            }
        }

        return new DenSnapshotMessage(figures, _combat is not null);
    }

    // ───────────────────────────── Partage ─────────────────────────────

    /// <summary>Ce que l'invité a tiré au sort dans le butin du combat en cours.</summary>
    private Dictionary<string, int> _guestLoot = new();

    /// <summary>Un coffre ouvert à deux : les pièces se partagent, les objets se tirent au sort. Renvoie la part du héros.</summary>
    private (int Copper, SortedDictionary<string, int> Items) ShareChest(string place, int copper, IReadOnlyDictionary<string, int> items, IRandom random, string den = "")
    {
        int sharers = _delver is null ? 1 : 2;
        IReadOnlyList<SortedDictionary<string, int>> shares = LootSplit.Among(items, sharers, random);
        IReadOnlyList<int> coins = LootSplit.Coins(copper, sharers);
        if (sharers > 1)
        {
            TellGuest(new SpoilsMessage(place, new Dictionary<string, int>(shares[1]), coins[1], den));
        }

        foreach ((string id, int count) in shares[0])
        {
            _inventory.Add(id, count);
        }

        _purse.Earn(coins[0]);
        return (coins[0], shares[0]);
    }

    // ───────────────────────────── Invité ─────────────────────────────

    private void OnDescent(DescentMessage descent)
    {
        bool news = descent.Den is not null && _hostBelow?.Den is null;
        _hostBelow = descent.Den is null ? null : descent;
        if (news)
        {
            _toasts.Show(null, $"{descent.Host} descend : {descent.Place}");
        }
    }

    /// <summary>À l'entrée où l'hôte est descendu : le rejoindre.</summary>
    private Offer? DescentOffer()
        => _hostBelow is { Den: not null } below && CoopRules.CanFollow(_heroCell, new HexCoord(below.Q, below.R))
            ? new Offer($"rejoindre {below.Host} : {below.Place}", () => Game.Instance.Net.Send(1, new FollowMessage(true, _heroCell.Q, _heroCell.R)), ContourKind.Use) { Detail = below.Place }
            : null;

    private void FollowHost()
    {
        // Tombé, ou l'hôte remonté, pendant que l'écran était noir.
        bool expected = _wayOpen;
        _wayOpen = false;
        if (!expected || InDen || _hostBelow is not { Den: { } address } below)
        {
            return;
        }

        GetReadyToDescend();
        foreach (Puppet puppet in _puppets.Values)
        {
            puppet.View.Visible = false;
        }

        _fightBelow = false;
        _followed = address;
        _den = DenView.Create(DenPlan.At(Seed, address), Grid.CellToWorld(new HexCoord(below.Q, below.R)), address.Style, address.Hatch);
        AddChild(_den);
        SettleBelow(_den);
        Log.Info(LogCategory, $"Descente avec l'hôte : {below.Place}.");
    }

    /// <summary>Invité : le souterrain où il se trouve.</summary>
    private DenAddress? _followed;

    /// <summary>La demande part une fois l'écran noir passé : la réponse ouvre une autre porte.</summary>
    private async void FollowDeeper()
    {
        while (_changingRoom)
        {
            await Frames(1);
        }

        if (_hostBelow is { Den: not null } below)
        {
            Game.Instance.Net.Send(1, new FollowMessage(true, below.Q, below.R));
        }
    }

    /// <summary>L'invité remonte seul : l'hôte continue.</summary>
    private void LeaveHostBelow()
    {
        Game.Instance.Net.Send(1, new FollowMessage(false));
        LeaveDen();
    }

    private void ClearShades()
    {
        foreach (Shade shade in _shades.Values)
        {
            shade.View.QueueFree();
        }

        _shades.Clear();
        _fightBelow = false;
    }

    /// <summary>Ce que l'invité fait à chaque image, où qu'il soit.</summary>
    private void ThinkGuest()
    {
        if (_guestNetId == 0)
        {
            // L'hôte charge peut-être encore son monde : on se présente jusqu'à ce qu'il réponde.
            if (_time >= _nextHelloAt && Game.Instance.Net.IsConnected)
            {
                _nextHelloAt = _time + 1.0;
                SendHello();
            }

            return;
        }

        if (_time >= _nextGuestGateAt)
        {
            // Les porches ne se dessinent qu'autour du héros ; en solo, c'est la route qui s'en charge.
            _nextGuestGateAt = _time + 0.5;
            if (!InDen)
            {
                RefreshGates();
            }

            SendSheet();
            ReadNotices();
        }

        SendWalk();
        WalkPuppets((float)GetProcessDeltaTime());

        if (_den is not { } den || _changingRoom)
        {
            return;
        }

        if (_hostBelow is { Den: { } next } && next.Dungeon != _followed?.Dungeon)
        {
            // L'hôte s'est enfoncé d'un étage : on le suit sans avoir à le redemander.
            _ = ThroughTheDoor(() =>
            {
                LeaveDen();
                FollowDeeper();
            });
            return;
        }

        if (_hostBelow is null)
        {
            // L'hôte est remonté, ou tombé : on ne reste pas seul dans un souterrain qui n'existe plus.
            _ = ThroughTheDoor(LeaveDen);
            return;
        }

        if (_time >= _nextDelverAt)
        {
            _nextDelverAt = _time + CoopRules.SnapshotInterval;
            Vec2 at = den.On(_heroView.GlobalPosition);
            Game.Instance.Net.Send(1, new DelverMessage(at.X, at.Y, _heroView.Rotation.Y, Pace, _heroHp), reliable: false);
        }
    }

    /// <summary>Tous ceux qui sont en bas, d'après l'hôte.</summary>
    private void ApplyDenSnapshot(DenSnapshotMessage snapshot)
    {
        if (_den is not { } den)
        {
            return;
        }

        if (snapshot.Fighting)
        {
            if (!_fightBelow)
            {
                StopWalking();
            }

            _fightBelow = true;
            return;
        }

        _fightBelow = false;
        foreach (DenFigure figure in snapshot.Figures)
        {
            if (_shades.TryGetValue(figure.Id, out Shade? shade) && shade.Figure.Type != figure.Type)
            {
                shade.View.QueueFree();
                _shades.Remove(figure.Id);
                shade = null;
            }

            if (shade is null)
            {
                if (NewShade(den, figure) is not { } born)
                {
                    continue;
                }

                _shades[figure.Id] = shade = born;
            }

            shade.Figure = figure;
            shade.View.Sneaking = figure.Sneaking;
            if (shade.View.Posture != figure.Posture)
            {
                shade.View.Posture = figure.Posture;
            }

            if (shade.Guard is { } guard)
            {
                MirrorAwareness(guard, figure.Wary, figure.Alerted);
            }
        }

        HashSet<int> there = snapshot.Figures.Select(f => f.Id).ToHashSet();
        foreach (int gone in _shades.Keys.Where(id => !there.Contains(id)).ToList())
        {
            _shades[gone].View.QueueFree();
            _shades.Remove(gone);
        }
    }

    private Shade? NewShade(DenView den, DenFigure figure)
    {
        MonsterResource? species = figure.Kind == NetEntityKind.Monster ? DenSpecies().FirstOrDefault(m => m.Id == figure.Type) : null;
        UnitVisualResource? visual = figure.Kind switch
        {
            NetEntityKind.Hero => VisualOf(_hostLook),
            NetEntityKind.Monster => species?.Visual,
            _ => Parties.SelectMany(p => p.Members).FirstOrDefault(m => m.Id == figure.Type)?.Visual,
        };
        if (visual is null)
        {
            Log.Warning(LogCategory, $"Inconnu sous terre : {figure.Kind} {figure.Type}.");
            return null;
        }

        UnitView view = UnitView.Create(visual, $"Shade{figure.Id}");
        AddChild(view);
        var at = new Vec2(figure.X, figure.Y);
        view.SnapTo(den.At(at));
        if (figure.Kind != NetEntityKind.Monster)
        {
            view.SetLabel(figure.Name, PartyLabelColor);
        }

        if (figure is { Kind: NetEntityKind.Party, Posture: not null })
        {
            // Le groupe qui se repose a des tabourets ; ils ne font pas partie du plan.
            den.Seat(at);
        }

        WorldMonster? guard = species is null ? null : new WorldMonster
        {
            NetId = figure.Id,
            Data = species,
            View = view,
            Home = _heroCell,
            Cell = _heroCell,
            LevelBonus = figure.Level - species.Level,
            DisplayName = figure.Name,
        };
        return new Shade(view, guard) { Figure = figure };
    }

    /// <summary>Tous ceux qu'on peut croiser sous terre : les espèces du monde, celles des donjons, et les bandits.</summary>
    private IEnumerable<MonsterResource> DenSpecies()
        => AllSpecies()
            .Concat(Catalog.Dungeons.SelectMany(d => d.Below.Prepend(d)).SelectMany(d => d.Master is { } master ? d.Dwellers.Append(master) : d.Dwellers))
            .Concat(new[] { Catalog.Living?.Thug, Catalog.Living?.Chief, Catalog.Living?.Archer }.OfType<MonsterResource>());

    private void WalkShades(DenView den, float delta)
    {
        foreach (Shade shade in _shades.Values)
        {
            Glide(shade.View, den.At(new Vec2(shade.Figure.X, shade.Figure.Y)), shade.Figure.Yaw, delta);
            if (shade.Guard is { } guard)
            {
                bool clear = den.Plan.Sees(new Vec2(shade.Figure.X, shade.Figure.Y), den.On(_heroView.GlobalPosition));
                Senses senses = shade.Figure.Asleep ? SensesOf(guard).Asleep() : SensesOf(guard);
                ShowAwareness(guard, clear ? Gap(guard) : float.MaxValue, senses with { SightRange = Mathf.Min(senses.SightRange, DenSight) });
            }
        }
    }

    private Offer? GuestDenOffer(DenView den, Vector3 hero)
    {
        if (_fightBelow)
        {
            return null;
        }

        if (_shades.Values.Select(s => s.Guard).OfType<WorldMonster>().Where(g => Gap(g) < SneakReach).OrderBy(Gap).FirstOrDefault() is { } prey)
        {
            return AttackOffer(prey, () => Game.Instance.Net.Send(1, new StrikeMessage(prey.NetId)));
        }

        if (CrawlOffer(den, hero) is { } crawl)
        {
            return crawl;
        }

        return Vec2.Distance(den.On(hero), den.Plan.Entrance) < 1.9f ? new Offer("remonter à l'air libre", () => _ = ThroughTheDoor(LeaveHostBelow), ContourKind.Use, den.WayOut!) : null;
    }

    /// <summary>Ce qu'il reçoit entre dans son sac, si son jeu connaît ces objets.</summary>
    private string Receive(IReadOnlyDictionary<string, int>? items, int copper)
    {
        var got = new List<string>();
        foreach ((string id, int count) in items ?? new Dictionary<string, int>())
        {
            bool core = ManaCores.SpeciesOf(id) is not null;
            if (count > 0 && (core || _itemsById.ContainsKey(id)))
            {
                _inventory.Add(id, count);
                got.Add($"{(core ? $"noyau de {MonsterDisplayName(ManaCores.SpeciesOf(id)!)}" : ItemName(id))} ×{count}");
            }
        }

        if (copper > 0)
        {
            _purse.Earn(copper);
            got.Add(Coins.Text(copper));
        }

        return got.Count == 0 ? "rien" : string.Join(", ", got);
    }

    private void OnSpoils(SpoilsMessage spoils)
    {
        string loot = Receive(spoils.Items, spoils.Copper);
        if (spoils.Den.Length > 0 && SiteOf(spoils.Den) is { } site)
        {
            loot += TakeKeepsake(site) ? $", {ItemName(site.Data.Keepsake!.Id)} ×1" : string.Empty;
            loot += LearnFromMaster(site);
        }

        foreach (string card in (spoils.Cards ?? new List<string>()).Where(c => _cardsById.ContainsKey(c)).Where(_progress.TryAddToCollection))
        {
            loot += $"\n[ SYSTÈME ]  Compétence acquise : {CardName(card).ToUpperInvariant()}. À placer dans le deck au feu de camp.";
        }

        Log.Info(LogCategory, $"{spoils.Title} : {loot}.");
        Game.Instance.Audio.Play(Sfx.Coins);
        Hud.Flash(spoils.Title, $"Pour toi : {loot}", 3.2);
        RefreshExplorationHud();
        SaveNow();
    }
}
