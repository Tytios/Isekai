using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Network;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Town;

namespace Isekai.Presentation.World;

/// <summary>
/// Multijoueur à deux (§12) : l'hôte fait tourner le monde, l'invité y promène son héros.
/// </summary>
/// <remarks>
/// <para>
/// <b>Hôte</b> : le héros de l'invité est un « groupe d'aventuriers » d'un seul membre, piloté à
/// distance (<see cref="WorldParty.RemotePeer"/>) : il se joint aux combats de l'hôte comme les
/// alliés (à <see cref="CoopRules.JoinRange"/> dalles), et les monstres qu'il croise l'affrontent
/// en combat résolu d'un coup (comme les groupes). L'hôte envoie dix instantanés par seconde.
/// </para>
/// <para>
/// <b>Invité</b> : même graine, donc même terrain ; il ne simule ni monstres, ni groupes, ni
/// directeur. Il affiche des « marionnettes » d'après les instantanés, marche librement et envoie
/// sa dalle à chaque pas. Il garde sa propre progression (sa sauvegarde).
/// </para>
/// <para>
/// Limites de cette première version : le combat au tour par tour à deux joueurs humains n'est
/// pas encore là (l'IA joue le héros de l'autre), et le transport est ENet (adresse IP) en
/// attendant les sockets de Steam.
/// </para>
/// </remarks>
public partial class WorldController
{
    private NetRole _role = NetRole.Offline;
    private int _nextNetId = 2;
    private double _nextSnapshotAt;
    private HexCoord? _sentCell;
    private readonly Dictionary<int, (UnitView View, HexCoord Cell)> _puppets = new();

    /// <summary>Identifiant réseau du héros de l'hôte dans les instantanés.</summary>
    private const int HostHeroNetId = 1;

    private bool IsGuest => _role == NetRole.Client;

    private void SetUpCoop()
    {
        NetworkService net = Game.Instance.Net;
        _role = net.Role;
        if (_role == NetRole.Offline)
        {
            return;
        }

        net.MessageReceived += OnNetMessage;
        net.PeerLeft += OnPeerLeft;
        if (IsGuest)
        {
            net.Connected += SendHello;
            net.ConnectionFailed += () => LeaveCoop("Impossible de rejoindre la partie.");
            // Déjà connecté pendant le chargement du monde : on se présente dès que tout est prêt.
            if (net.IsConnected)
            {
                Callable.From(SendHello).CallDeferred();
            }
        }

        TreeExiting += () =>
        {
            net.MessageReceived -= OnNetMessage;
            net.PeerLeft -= OnPeerLeft;
            net.Connected -= SendHello;
            // Quitter le monde (retour au menu) met fin à la partie à deux.
            net.Stop();
        };
        Log.Info(LogCategory, IsGuest ? "Partie à deux : invité." : "Partie à deux : hôte, en attente d'un invité.");
    }

    private void ThinkCoop()
    {
        if (_role == NetRole.Host && _time >= _nextSnapshotAt && _parties.FirstOrDefault(p => p.RemotePeer is not null) is { RemotePeer: { } peer } guest)
        {
            _nextSnapshotAt = _time + CoopRules.SnapshotInterval;
            Game.Instance.Net.Send(peer, Snapshot(guest.Cell), reliable: false);
        }
    }

    private void OnNetMessage(long peer, NetMessage message)
    {
        switch (message)
        {
            case HelloMessage hello when _role == NetRole.Host:
                AdmitGuest(peer, hello);
                break;
            case PositionMessage position when _role == NetRole.Host:
                MoveGuest(peer, new HexCoord(position.Q, position.R), position.Hp);
                break;
            case WelcomeMessage welcome when IsGuest:
                OnWelcome(welcome);
                break;
            case SnapshotMessage snapshot when IsGuest:
                ApplySnapshot(snapshot);
                break;
            case CombatReportMessage report when IsGuest:
                ApplyReport(report);
                break;
            case NoticeMessage notice when IsGuest:
                Hud.Flash(notice.Title, notice.Text, 2.6);
                break;
        }
    }

    // ───────────────────────────── Hôte ─────────────────────────────

    private void AdmitGuest(long peer, HelloMessage hello)
    {
        (bool accepted, string reason) = CoopRules.Admit(hello, _parties.Count(p => p.RemotePeer is not null));
        if (!accepted)
        {
            Game.Instance.Net.Send(peer, new WelcomeMessage(Seed, 0, 0, 0, false, reason));
            return;
        }

        // Le héros de l'invité, avec son nom, son niveau et ses cartes (celles que l'hôte connaît).
        var member = new AdventurerResource
        {
            Id = "guest",
            Name = hello.Name,
            Level = hello.Level,
            MaxHp = hello.MaxHp,
            DecisionPoints = hello.DecisionPoints,
            Visual = VisualOf(hello.Look),
            FleeHealthRatio = 0f,
        };
        foreach (string cardId in hello.Deck)
        {
            if (_cardsById.TryGetValue(cardId, out CardResource? card))
            {
                member.Deck.Add(card);
            }
        }

        HexCoord start = _heroCell.Neighbors().FirstOrDefault(c => _map.IsWalkable(c) && PartyAt(c) is null && _monsters.All(m => m.Cell != c), _heroCell);
        SpawnParty(new AdventurerPartyResource { Name = hello.Name, Members = new Godot.Collections.Array<AdventurerResource> { member }, Start = new Vector2I(start.Q, start.R) });
        WorldParty guest = _parties[^1];
        guest.RemotePeer = peer;
        guest.Members[0].Mana = hello.Mana;
        guest.Members[0].SpellPower = hello.SpellPower;
        guest.Members[0].Hp = System.Math.Clamp(hello.Hp, 1, hello.MaxHp);
        Game.Instance.Net.Send(peer, new WelcomeMessage(Seed, guest.NetId, guest.Cell.Q, guest.Cell.R, true, Look: _look));
        RefreshWorldLifeVisibility();
        Hud.Flash("PARTIE À DEUX", $"{hello.Name} (niv. {hello.Level}) vous rejoint.", 2.6);
        Log.Info(LogCategory, $"Invité admis : {hello.Name}, niveau {hello.Level}, deck {string.Join(", ", hello.Deck)}.");
    }

    /// <summary>L'invité a fait un pas : son héros suit, et les monstres hostiles voisins l'attaquent.</summary>
    private void MoveGuest(long peer, HexCoord cell, int hp)
    {
        if (_parties.FirstOrDefault(p => p.RemotePeer == peer) is not { } guest || guest.Busy || !IsLand(cell))
        {
            return;
        }

        guest.Members[0].Hp = System.Math.Clamp(hp, 1, guest.Members[0].Data.MaxHp);
        if (guest.Cell != cell)
        {
            MoveParty(guest, cell);
            RefreshChunks();
        }

        WorldMonster? foe = _monsters
            .Where(m => !m.Busy && m.Cell.DistanceTo(cell) <= 1)
            .Where(m => !Isekai.Simulation.World.ExplorationAi.Avoids(m.Level, guest.Members[0].Data.Level, m.Data.AvoidLevelGap))
            .OrderBy(m => m.Cell.DistanceTo(cell))
            .FirstOrDefault();
        if (foe is not null && _combat is null)
        {
            Log.Info(LogCategory, $"{guest.Data.Name} croise {foe.DisplayName}.");
            StartPartyHunt(guest, foe, PackOf(foe));
        }
    }

    private void OnPeerLeft(long peer)
    {
        if (IsGuest)
        {
            LeaveCoop("L'hôte a fermé la partie.");
            return;
        }

        foreach (WorldParty guest in _parties.Where(p => p.RemotePeer == peer).ToList())
        {
            _parties.Remove(guest);
            foreach (PartyMember member in guest.Members)
            {
                member.View.QueueFree();
            }

            Hud.Flash("PARTIE À DEUX", $"{guest.Data.Name} est parti.", 2.2);
        }
    }

    /// <summary>Instantané du monde autour de l'invité.</summary>
    private SnapshotMessage Snapshot(HexCoord around)
    {
        var entities = new List<NetEntity> { new(HostHeroNetId, NetEntityKind.Hero, "hero", Hero.Name, _heroCell.Q, _heroCell.R, _heroHp, _progress.Level, _combat is not null) };
        entities.AddRange(_monsters
            .Where(m => m.Cell.DistanceTo(around) <= CoopRules.InterestRadius)
            .Select(m => new NetEntity(m.NetId, NetEntityKind.Monster, m.Data.Id, m.DisplayName, m.Cell.Q, m.Cell.R, m.Hp, m.Level, m.Busy)));
        entities.AddRange(_parties
            .Where(p => p.RemotePeer is null && p.Cell.DistanceTo(around) <= CoopRules.InterestRadius && p.Members.Count > 0)
            .Select(p => new NetEntity(p.NetId, NetEntityKind.Party, string.Join(",", p.Members.Select(m => m.Data.Id)), p.Data.Name, p.Cell.Q, p.Cell.R, p.Members.Sum(m => m.Hp), p.Members.Max(m => m.Data.Level), p.Busy)));
        return new SnapshotMessage(_time, DayClock.Hour(PlaySeconds), entities);
    }

    /// <summary>Après un combat où l'invité était engagé (le sien ou celui de l'hôte) : on le lui raconte.</summary>
    private void ReportToGuest(WorldParty guest, string text, bool won, int xp)
    {
        if (guest.RemotePeer is not { } peer || guest.Members.Count == 0)
        {
            return;
        }

        PartyMember member = guest.Members[0];
        bool fell = member.Hp <= 0;
        if (fell)
        {
            // Il se réveille au village, PV pleins (comme le héros de l'hôte).
            member.Hp = member.Data.MaxHp;
            guest.Cell = VillageCell;
            member.View.SnapTo(Grid.CellToWorld(VillageCell) + member.Offset);
        }

        Game.Instance.Net.Send(peer, new CombatReportMessage(text, won, member.Hp, xp, fell, member.Mana ?? 0, member.Casts));
        member.Casts = 0;
    }

    // ───────────────────────────── Invité ─────────────────────────────

    private void SendHello()
    {
        int decisionPoints = System.Math.Max(1, Hero.DecisionPoints + _progress.Rules.BonusDecisionPoints(_progress.Level));
        Game.Instance.Net.Send(1, new HelloMessage(NetMessage.Version, Hero.Name, _progress.Level, MaxHeroHp, _heroHp, decisionPoints, _progress.Deck.ToList(), _magic.Mana, HeroSpellPower, _look));
    }

    private void OnWelcome(WelcomeMessage welcome)
    {
        if (!welcome.Accepted)
        {
            LeaveCoop($"Refusé par l'hôte : {welcome.Reason}");
            return;
        }

        if (welcome.Seed != Seed)
        {
            Log.Warning(LogCategory, $"Graine différente de l'hôte ({welcome.Seed} au lieu de {Seed}) : le terrain ne correspondra pas.");
        }

        _hostLook = welcome.Look;
        _guestNetId = welcome.HeroNetId;
        _heroCell = new HexCoord(welcome.Q, welcome.R);
        _heroView.GlobalPosition = Grid.CellToWorld(_heroCell);
        CameraRig.SnapTo(_heroView.GlobalPosition);
        RefreshFog(force: true);
        Hud.Flash("PARTIE À DEUX", "Tu as rejoint la partie de l'hôte.", 2.4);
    }

    private int _guestNetId;

    /// <summary>L'invité envoie sa dalle à l'hôte quand il en change.</summary>
    private void SendGuestPosition()
    {
        if (!IsGuest || _guestNetId == 0 || _sentCell == _heroCell)
        {
            return;
        }

        _sentCell = _heroCell;
        Game.Instance.Net.Send(1, new PositionMessage(_heroCell.Q, _heroCell.R, _heroHp));
    }

    /// <summary>Met les marionnettes à jour d'après l'instantané de l'hôte.</summary>
    private void ApplySnapshot(SnapshotMessage snapshot)
    {
        var seen = new HashSet<int>();
        foreach (NetEntity entity in snapshot.Entities.Where(e => e.Id != _guestNetId))
        {
            seen.Add(entity.Id);
            var cell = new HexCoord(entity.Q, entity.R);
            if (!_puppets.TryGetValue(entity.Id, out (UnitView View, HexCoord Cell) puppet))
            {
                if (PuppetVisual(entity) is not { } visual)
                {
                    continue;
                }

                UnitView view = UnitView.Create(visual, $"Net{entity.Id}");
                AddChild(view);
                view.GlobalPosition = Grid.CellToWorld(cell);
                puppet = (view, cell);
            }

            if (puppet.Cell != cell)
            {
                if (puppet.Cell.DistanceTo(cell) > 2)
                {
                    puppet.View.SnapTo(Grid.CellToWorld(cell));
                }
                else
                {
                    _ = puppet.View.MoveAlong(new[] { Grid.CellToWorld(cell) }, MonsterWalkSpeed * 1.4f);
                }
            }

            puppet.View.SetLabel(entity.Busy ? $"{entity.Name} (combat)" : entity.Name, entity.Kind == NetEntityKind.Monster ? new Color(1f, 0.72f, 0.62f) : PartyLabelColor);
            puppet.View.Visible = _fog.IsVisible(cell) && _combat is null;
            _puppets[entity.Id] = (puppet.View, cell);
        }

        foreach (int gone in _puppets.Keys.Where(id => !seen.Contains(id)).ToList())
        {
            _puppets[gone].View.QueueFree();
            _puppets.Remove(gone);
        }
    }

    private UnitVisualResource? PuppetVisual(NetEntity entity) => entity.Kind switch
    {
        NetEntityKind.Hero => VisualOf(_hostLook),
        NetEntityKind.Monster => AllSpecies().FirstOrDefault(m => m.Id == entity.Type)?.Visual,
        _ => Parties.SelectMany(p => p.Members).FirstOrDefault(m => m.Id == entity.Type.Split(',')[0])?.Visual,
    };

    private IEnumerable<MonsterResource> AllSpecies()
    {
        var known = Species.ToList();
        return known.Concat(known.Select(m => m.EvolvesInto).OfType<MonsterResource>()).Distinct();
    }

    private void ApplyReport(CombatReportMessage report)
    {
        _heroHp = System.Math.Clamp(report.Hp, 1, MaxHeroHp);
        string text = report.Text;
        if (report.Xp > 0)
        {
            ProgressReport progress = _progress.Apply(new CombatRewards(report.Xp, _progress.Deck.ToDictionary(id => id, _ => new CardReward(report.Xp, 1))));
            text += $"\n+{report.Xp} XP" + (progress.LevelsGained > 0 ? $" · niveau {_progress.Level} !" : string.Empty);
        }

        string magic = string.Join("\n", GrowMagic(report.Mana, report.Casts));
        text += magic.Length > 0 ? "\n" + magic : string.Empty;
        if (report.Fell)
        {
            int lost = Mathf.FloorToInt(_purse.Copper * Isekai.Simulation.Town.DeathReturn.HamletLoss);
            _purse.TrySpend(lost);
            _heroCell = Village is not null ? VillageCell : HexCoord.Zero;
            _heroView.SnapTo(Grid.CellToWorld(_heroCell));
            CameraRig.SnapTo(_heroView.GlobalPosition);
            RefreshFog(force: true);
            text += $"\nTu te réveilles au village ({Coins.Text(lost)} en moins).";
        }

        Log.Info(LogCategory, $"Compte rendu de l'hôte : {text.Replace('\n', ' ')}");
        Hud.Flash(report.Won ? "VICTOIRE" : report.Fell ? "DÉFAITE" : "COMBAT", text, 3.0);
        RefreshExplorationHud();
        SaveIfDue();
    }

    /// <summary>Fin de la partie à deux côté invité : retour au menu principal.</summary>
    private void LeaveCoop(string reason)
    {
        Log.Warning(LogCategory, reason);
        Game.Instance.Net.Stop();
        Game.Instance.Flow.ChangeState(GameStateId.MainMenu);
    }
}
