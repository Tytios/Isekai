using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Network;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Saves;
using Isekai.Simulation.Town;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>
/// Multijoueur à deux (§12) : l'hôte fait tourner le monde, l'invité y promène son héros.
/// </summary>
/// <remarks>
/// <para>
/// <b>Hôte</b> : le héros de l'invité est un « groupe d'aventuriers » d'un seul membre, piloté à
/// distance (<see cref="WorldParty.RemotePeer"/>) : il se joint aux combats de l'hôte comme les
/// alliés (à <see cref="CoopRules.JoinRange"/> dalles). L'hôte envoie dix instantanés par seconde.
/// </para>
/// <para>
/// <b>Invité</b> : même graine, donc même terrain ; il ne simule ni monstres, ni groupes, ni
/// directeur. Il affiche des « marionnettes » d'après les instantanés, marche librement et envoie
/// sa dalle à chaque pas.
/// </para>
/// <para>
/// <b>Personnage et monde</b> (<see cref="WorldVisit"/>) : l'invité reçoit le monde de l'hôte avant de charger la scène
/// (<see cref="Core.States.ExplorationState"/>). Il y joue son propre personnage, seul sauvegardé chez lui ; ce que ce
/// monde doit retenir de lui est gardé par l'hôte.
/// </para>
/// <para>
/// Les combats sont dans WorldController.SharedFight.cs.
/// </para>
/// </remarks>
public partial class WorldController
{
    private NetRole _role = NetRole.Offline;
    private int _nextNetId = 2;

    /// <summary>Ce que ce monde retient des amis de passage, par personnage ; et, chez l'hôte, qui est derrière chaque connexion.</summary>
    private readonly Dictionary<string, VisitorSave> _visitors = new();
    private readonly Dictionary<long, string> _visitorOf = new();
    private double _nextSnapshotAt;
    private bool _toldToFinish;

    /// <summary>Le monde est chargé : avant cela, on n'a rien à dire à l'autre, ni rien à lui répondre.</summary>
    private bool _worldOpen;
    private double _nextHelloAt;
    private readonly Dictionary<int, Puppet> _puppets = new();

    /// <summary>Le monde est entièrement chargé. Avant, on n'ouvre pas à l'ami : il en recevrait une copie inachevée (il refrappe chaque seconde).</summary>
    private bool _worldReady;

    /// <summary>Invité : la silhouette d'une créature du monde de l'hôte.</summary>
    private sealed record Puppet(UnitView View, HexCoord Cell, NetEntity Entity)
    {
        /// <summary>Un monstre : ce qu'il a remarqué se voit au-dessus de lui.</summary>
        public WorldMonster? Beast { get; init; }
    }

    /// <summary>Le modèle d'aventurier du héros de l'invité, chez l'hôte.</summary>
    private const string GuestId = "guest";

    /// <summary>Hôte : l'invité est parti au milieu d'un combat ; son héros le finit, puis disparaît.</summary>
    private long? _goneInFight;

    /// <summary>Identifiant réseau du héros de l'hôte dans les instantanés.</summary>
    private const int HostHeroNetId = 1;

    private bool IsGuest => _role == NetRole.Client;

    private void SetUpCoop()
    {
        NetworkService net = Game.Instance.Net;
        _role = net.Role;
        net.MessageReceived += OnNetMessage;
        net.PeerLeft += OnPeerLeft;
        net.RoleChanged += OnDoorChanged;
        TreeExiting += () =>
        {
            net.MessageReceived -= OnNetMessage;
            net.PeerLeft -= OnPeerLeft;
            net.RoleChanged -= OnDoorChanged;
            // Quitter le monde (retour au menu) met fin à la partie à deux. On laisse d'abord sa trace.
            LeaveTrace();
            net.Stop();
        };
        if (_role != NetRole.Offline)
        {
            Log.Info(LogCategory, IsGuest ? "Partie à deux : invité." : "Partie à deux : hôte, en attente d'un invité.");
        }
    }

    /// <summary>On ouvre sa porte en pleine partie. Un invité, lui, reste un invité jusqu'à ce qu'il quitte ce monde.</summary>
    private void OnDoorChanged() => _role = IsGuest ? _role : Game.Instance.Net.Role;

    /// <summary>Une invitation acceptée pendant qu'on joue : la question attend un moment calme.</summary>
    private void AnswerInvitation()
    {
        if (Game.Instance.Net.Invitation is not { } visit || !_worldReady || _changingRoom)
        {
            return;
        }

        if (_combat is not null)
        {
            if (!_toldToFinish)
            {
                _toldToFinish = true;
                _toasts.Show(null, $"{visit.Who} t'attend : finis d'abord ce combat");
            }

            return;
        }

        if (!MenuOpen)
        {
            _toldToFinish = false;
            _pauseMenu.Open();
        }
    }

    private void ThinkCoop()
    {
        AnswerInvitation();
        if (IsGuest)
        {
            ThinkGuest();
        }
        else if (_role == NetRole.Host && _parties.FirstOrDefault(p => p.RemotePeer is not null) is { RemotePeer: { } peer } guest)
        {
            float delta = (float)GetProcessDeltaTime();
            WalkFriend(guest, delta);
            KeepWorldTurning(delta);
            if (_time < _nextSnapshotAt)
            {
                return;
            }

            _nextSnapshotAt = _time + CoopRules.SnapshotInterval;
            Game.Instance.Net.Send(peer, IsBelow(guest) && _den is { } den ? DenSnapshot(den) : Snapshot(guest.Cell), reliable: false);
        }
    }

    private void OnNetMessage(long peer, NetMessage message)
    {
        if (!_worldOpen)
        {
            return;
        }

        switch (message)
        {
            case KnockMessage knock when _role == NetRole.Host && _worldReady:
                ShowWorld(peer, knock);
                break;
            case TraceMessage trace when _role == NetRole.Host && _visitorOf.TryGetValue(peer, out string? visitor):
                _visitors[visitor] = trace.Trace;
                break;
            case HelloMessage hello when _role == NetRole.Host:
                AdmitGuest(peer, hello);
                break;
            case WalkerMessage walk when _role == NetRole.Host:
                MoveGuest(peer, walk);
                break;
            case FarewellMessage when IsGuest:
                LeaveCoop("Ton ami t'a raccompagné à la porte.");
                break;
            case CreditMessage credit when IsGuest:
                OnCredit(credit);
                break;
            case NoticesMessage notices when IsGuest:
                _noticesToRead = notices;
                break;
            case WelcomeMessage welcome when IsGuest:
                OnWelcome(welcome);
                break;
            case OutfitMessage outfit when IsGuest:
                _hostLook = outfit.Look;
                foreach (Puppet host in _puppets.Values.Where(p => p.Entity.Kind == NetEntityKind.Hero))
                {
                    host.View.Restyle(VisualOf(_hostLook));
                }

                break;
            case OutfitMessage outfit when _role == NetRole.Host && _parties.FirstOrDefault(p => p.RemotePeer == peer) is { } friend:
                friend.Members[0].Data.Visual = VisualOf(outfit.Look);
                friend.Members[0].View.Restyle(friend.Members[0].Data.Visual!);
                break;
            case SnapshotMessage snapshot when IsGuest:
                ApplySnapshot(snapshot);
                break;
            case CombatReportMessage report when IsGuest && _combat is not null:
                // Il regarde encore son combat : le récit attendra.
                _pendingReport = report;
                break;
            case CombatReportMessage report when IsGuest:
                ApplyReport(report);
                break;
            case FollowMessage follow when _role == NetRole.Host:
                OnFollow(peer, follow);
                break;
            case FollowMessage { Below: true } when IsGuest:
                _wayOpen = true;
                _ = ThroughTheDoor(FollowHost);
                break;
            case DelverMessage delver when _role == NetRole.Host:
                OnDelverMoved(peer, delver);
                break;
            case StrikeMessage strike when _role == NetRole.Host:
                OnStrike(peer, strike.Target);
                break;
            case DescentMessage descent when IsGuest:
                OnDescent(descent);
                break;
            case DenSnapshotMessage den when IsGuest:
                ApplyDenSnapshot(den);
                break;
            case SpoilsMessage spoils when IsGuest:
                OnSpoils(spoils);
                break;
            case FighterMessage fighter when _role == NetRole.Host:
                OnFighterSheet(peer, fighter.Sheet);
                break;
            case FightOpenMessage open when IsGuest:
                OpenSharedFight(open);
                break;
            case LoneFightMessage lone when IsGuest:
                OpenLoneFight(lone);
                break;
            case LoneFightOverMessage over when _role == NetRole.Host && _parties.FirstOrDefault(p => p.RemotePeer == peer) is { } fighter:
                SettleLoneFight(fighter, over);
                break;
            case FightJoinMessage or FightStepMessage or FightAskMessage or FightPlanMessage or FightReadyMessage or FightThreatMessage or FightLeaveMessage:
                OnFightMessage(message);
                break;
            case NoticeMessage notice when IsGuest:
                Hud.Flash(notice.Title, notice.Text, 2.6);
                break;
        }
    }

    // ───────────────────────────── Hôte ─────────────────────────────

    /// <summary>Un ami frappe à la porte : on lui montre notre monde, et ce qu'il s'y rappelle.</summary>
    private void ShowWorld(long peer, KnockMessage knock)
    {
        if (knock.ProtocolVersion != NetMessage.Version)
        {
            Game.Instance.Net.Send(peer, new WelcomeMessage(Seed, 0, 0, 0, false, "Vos deux jeux n'ont pas la même version."));
            return;
        }

        Game.Instance.Net.Send(peer, new WorldMessage(WorldVisit.Show(CaptureSave()), _visitors.GetValueOrDefault(knock.HeroId), VillageCell.Q, VillageCell.R));
    }

    /// <summary>Invité : le monde de l'ami retient ce que ce personnage y a fait.</summary>
    private void LeaveTrace()
    {
        if (IsGuest && _guestNetId != 0)
        {
            Game.Instance.Net.Send(1, new TraceMessage(WorldVisit.Remember(CaptureSave(), Hero.Name)));
        }
    }

    private void AdmitGuest(long peer, HelloMessage hello)
    {
        if (_parties.Any(p => p.RemotePeer == peer))
        {
            // Il s'est présenté deux fois avant d'avoir notre réponse.
            return;
        }

        (bool accepted, string reason) = CoopRules.Admit(hello, _parties.Count(p => p.RemotePeer is not null));
        if (!accepted)
        {
            Game.Instance.Net.Send(peer, new WelcomeMessage(Seed, 0, 0, 0, false, reason));
            return;
        }

        // Le héros de l'invité, avec son nom, son niveau et ses cartes (celles que l'hôte connaît).
        var member = new AdventurerResource
        {
            Id = GuestId,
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

        // Au village, jamais à côté de l'hôte : il est peut-être en plein combat, ou au fond d'un donjon.
        HexCoord start = VillageCell;
        SpawnParty(new AdventurerPartyResource { Name = hello.Name, Members = new Godot.Collections.Array<AdventurerResource> { member }, Start = new Vector2I(start.Q, start.R) });
        WorldParty guest = _parties[^1];
        guest.RemotePeer = peer;
        guest.Cell = start;
        foreach (PartyMember arrival in guest.Members)
        {
            // Il se montrera à son premier pas, là où il est vraiment.
            arrival.View.Visible = false;
        }

        if (hello.HeroId.Length > 0)
        {
            _visitorOf[peer] = hello.HeroId;
        }

        guest.Members[0].Mana = hello.Mana;
        guest.Members[0].SpellPower = hello.SpellPower;
        guest.Members[0].Hp = System.Math.Clamp(hello.Hp, 1, hello.MaxHp);
        Game.Instance.Net.Send(peer, new WelcomeMessage(Seed, guest.NetId, guest.Cell.Q, guest.Cell.R, true, Look: _look));
        if (_descentHere is { } descent)
        {
            Game.Instance.Net.Send(peer, descent);
        }

        TellNotices();
        RefreshWorldLifeVisibility();
        Hud.Flash("PARTIE À DEUX", $"{hello.Name} (niv. {hello.Level}) vous rejoint.", 2.6);
        Log.Info(LogCategory, $"Invité admis : {hello.Name}, niveau {hello.Level}, deck {string.Join(", ", hello.Deck)}.");
    }

    private void OnPeerLeft(long peer)
    {
        if (IsGuest)
        {
            LeaveCoop("Ton ami a fermé sa partie.");
            return;
        }

        foreach (WorldParty guest in _parties.Where(p => p.RemotePeer == peer).ToList())
        {
            // Son combat en solitaire s'arrête là ; celui qu'on partageait, le jeu le finit à sa place.
            SettleLoneFight(guest, new LoneFightOverMessage(new List<LoneFate>(), false));
            _combat?.OtherLeft();
            if (guest.Members.Any(m => m.View.Armed) && (_combat is not null || guest.Busy && !IsBelow(guest)))
            {
                // Son corps est encore sur la carte du combat.
                _goneInFight = peer;
                continue;
            }

            DropGuest(guest);
        }
    }

    private void DropGuest(WorldParty guest)
    {
        _delver = IsBelow(guest) ? null : _delver;
        _friendWalk = null;
        _parties.Remove(guest);
        foreach (PartyMember member in guest.Members)
        {
            member.View.QueueFree();
        }

        Hud.Flash("PARTIE À DEUX", $"{guest.Data.Name} est parti.", 2.2);
    }

    /// <summary>Instantané du monde autour de l'invité.</summary>
    private SnapshotMessage Snapshot(HexCoord around)
    {
        bool fighting = _combat is not null;
        var entities = new List<NetEntity>
        {
            Placed(new(HostHeroNetId, NetEntityKind.Hero, "hero", Hero.Name, _heroCell.Q, _heroCell.R, _heroHp, _progress.Level, fighting, Sneaking: _crouching, Room: fighting ? string.Empty : RoomKey), _heroView, _heroCell, fighting),
        };
        entities.AddRange(_monsters
            .Where(m => m.Cell.DistanceTo(around) <= CoopRules.InterestRadius)
            .Select(m => Placed(new NetEntity(m.NetId, NetEntityKind.Monster, m.Data.Id, m.DisplayName, m.Cell.Q, m.Cell.R, m.Hp, m.Level, m.Busy, Wary: m.Awareness.Level, Alerted: m.Awareness.Alerted), m.View, m.Cell, m.Busy)));
        entities.AddRange(_parties
            .Where(p => p.RemotePeer is null && p.Cell.DistanceTo(around) <= CoopRules.InterestRadius && p.Members.Count > 0)
            .Select(p => Placed(new NetEntity(p.NetId, NetEntityKind.Party, string.Join(",", p.Members.Select(m => m.Data.Id)), p.Data.Name, p.Cell.Q, p.Cell.R, p.Members.Sum(m => m.Hp), p.Members.Max(m => m.Data.Level), p.Busy), p.Members[0].View, p.Cell, p.Busy)));
        return new SnapshotMessage(PlaySeconds, entities);
    }

    /// <summary>Après un combat où l'invité était engagé : on lui raconte ce qu'il y a gagné, ou perdu (PV à zéro).</summary>
    private void SendReport(WorldParty guest, string text, bool won, CombatRewards? gains, Dictionary<string, int> loot, bool retreat = false)
    {
        if (guest.RemotePeer is not { } peer || guest.Members.Count == 0)
        {
            return;
        }

        PartyMember member = guest.Members[0];
        bool fell = member.Hp <= 0;
        // S'il est tombé, il se réveille PV pleins (comme le héros de l'hôte).
        Game.Instance.Net.Send(peer, new CombatReportMessage(text, won, fell ? member.Data.MaxHp : member.Hp, gains?.CharacterXp ?? 0, fell, member.Mana ?? 0, member.Casts, loot, gains?.Cards.ToDictionary(c => c.Key, c => c.Value), retreat));
        member.Casts = 0;
    }

    /// <summary>L'invité est tombé : il se réveille au village.</summary>
    private void WakeGuest(WorldParty guest)
    {
        guest.Members[0].Hp = guest.Members[0].Data.MaxHp;
        guest.Cell = VillageCell;
        _friendWalk = null;
        _delver = IsBelow(guest) ? null : _delver;
        guest.Busy = false;
        RenewGuestView(guest);
        guest.Members[0].View.SnapTo(StandingSpot(VillageCell) + guest.Members[0].Offset);
    }

    /// <summary>Un corps tombé ne se relève pas : il en faut un neuf.</summary>
    private void RenewGuestView(WorldParty guest)
    {
        PartyMember member = guest.Members[0];
        member.View.QueueFree();
        member.View = UnitView.Create(member.Data.Visual!, GuestId);
        AddChild(member.View);
        member.View.SetLabel(guest.Data.Name, PartyLabelColor, throughWalls: true);
    }

    // ───────────────────────────── Invité ─────────────────────────────

    /// <summary>J'ai changé de tenue : l'autre joueur le voit.</summary>
    private void TellOutfit()
    {
        if (IsGuest && _guestNetId != 0)
        {
            Game.Instance.Net.Send(1, new OutfitMessage(_look));
        }
        else if (_role == NetRole.Host)
        {
            foreach (long peer in _parties.Select(p => p.RemotePeer).OfType<long>())
            {
                Game.Instance.Net.Send(peer, new OutfitMessage(_look));
            }
        }
    }

    private void SendHello()
    {
        int decisionPoints = System.Math.Max(1, Hero.DecisionPoints + _progress.Rules.BonusDecisionPoints(_progress.Level));
        Game.Instance.Net.Send(1, new HelloMessage(NetMessage.Version, Hero.Name, _progress.Level, MaxHeroHp, _heroHp, decisionPoints, _progress.Deck.Concat(StancesOf(_loadout)).ToList(), _magic.Mana, HeroSpellPower, _look, _saves.HeroId));
    }

    private void OnWelcome(WelcomeMessage welcome)
    {
        if (!welcome.Accepted)
        {
            LeaveCoop(welcome.Reason);
            return;
        }

        if (welcome.Seed != Seed)
        {
            Log.Warning(LogCategory, $"Graine différente de l'hôte ({welcome.Seed} au lieu de {Seed}) : le terrain ne correspondra pas.");
        }

        _hostLook = welcome.Look;
        _guestNetId = welcome.HeroNetId;
        _heroCell = new HexCoord(welcome.Q, welcome.R);
        _heroView.GlobalPosition = StandingSpot(_heroCell);
        CameraRig.SnapTo(_heroView.GlobalPosition);
        RefreshFog(force: true);
        Hud.Flash("PARTIE À DEUX", "Tu es dans le monde de ton ami, avec ton personnage.", 2.4);
    }

    private int _guestNetId;

    /// <summary>Met les marionnettes à jour d'après l'instantané de l'hôte.</summary>
    private void ApplySnapshot(SnapshotMessage snapshot)
    {
        if (System.Math.Abs(snapshot.PlaySeconds - PlaySeconds) > 2)
        {
            _playSecondsAtLoad += snapshot.PlaySeconds - PlaySeconds;
        }

        var seen = new HashSet<int>();
        foreach (NetEntity entity in snapshot.Entities.Where(e => e.Id != _guestNetId))
        {
            seen.Add(entity.Id);
            var cell = new HexCoord(entity.Q, entity.R);
            if (!_puppets.TryGetValue(entity.Id, out Puppet? puppet))
            {
                if (PuppetVisual(entity) is not { } visual)
                {
                    continue;
                }

                UnitView view = UnitView.Create(visual, $"Net{entity.Id}");
                AddChild(view);
                view.GlobalPosition = new Vector3(entity.X, entity.Y, entity.Z);
                puppet = new Puppet(view, cell, entity) { Beast = BeastOf(entity, view, cell) };
            }

            puppet.View.SetLabel(entity.Busy ? $"{entity.Name} (combat)" : entity.Name, entity.Kind == NetEntityKind.Monster ? new Color(1f, 0.72f, 0.62f) : PartyLabelColor);
            _puppets[entity.Id] = puppet with { Cell = cell, Entity = entity };
        }

        foreach (int gone in _puppets.Keys.Where(id => !seen.Contains(id)).ToList())
        {
            _puppets[gone].View.QueueFree();
            _puppets.Remove(gone);
        }
    }

    private WorldMonster? BeastOf(NetEntity entity, UnitView view, HexCoord cell)
        => entity.Kind == NetEntityKind.Monster && AllSpecies().FirstOrDefault(m => m.Id == entity.Type) is { } species
            ? new WorldMonster { NetId = entity.Id, Data = species, View = view, Home = cell, Cell = cell, LevelBonus = entity.Level - species.Level, DisplayName = entity.Name }
            : null;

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
            // Seules les cartes jouées progressent ; d'un combat lointain, on ne sait pas lesquelles : tout le deck en profite.
            Dictionary<string, CardReward> cards = report.Cards is { Count: > 0 } played
                ? played.Where(c => _progress.Collection.Contains(c.Key)).ToDictionary(c => c.Key, c => c.Value)
                : _progress.Deck.Concat(StancesOf(_loadout)).Distinct().ToDictionary(id => id, _ => new CardReward(report.Xp, 1));
            ProgressReport progress = _progress.Apply(new CombatRewards(report.Xp, cards));
            text += $"\n+{report.Xp} XP" + (progress.LevelsGained > 0 ? $" · niveau {_progress.Level} !" : string.Empty);
        }

        if (report.Won || report.Loot is { Count: > 0 })
        {
            text += $"\nTa part du butin : {Receive(report.Loot, 0)}";
        }

        if (report.Retreat && _den is { } den)
        {
            // On ne fuit pas à travers les murs.
            _heroView.SnapTo(den.At(den.Plan.Entrance));
            CameraRig.SnapTo(_heroView.GlobalPosition);
        }

        string magic = string.Join("\n", GrowMagic(report.Mana, report.Casts));
        text += magic.Length > 0 ? "\n" + magic : string.Empty;
        if (report.Fell)
        {
            int lost = Mathf.FloorToInt(_purse.Copper * Isekai.Simulation.Town.DeathReturn.HamletLoss);
            _purse.TrySpend(lost);
            // Tombé sous terre, il en sort d'abord.
            _wayOpen = false;
            LeaveDen();
            _heroCell = Village is not null ? VillageCell : HexCoord.Zero;
            _heroView.SnapTo(StandingSpot(_heroCell));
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
        // Avant de raccrocher : sinon ce monde oublierait ce qu'on vient d'y faire.
        LeaveTrace();
        Log.Warning(LogCategory, reason);
        Game.Instance.Net.Farewell = $"{reason}\nTon personnage garde tout ce qu'il a gagné.";
        Game.Instance.Net.Stop();
        Game.Instance.Flow.ChangeState(GameStateId.MainMenu);
    }
}
