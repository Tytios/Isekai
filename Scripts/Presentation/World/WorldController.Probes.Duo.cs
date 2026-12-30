using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Isekai.Core;
using Isekai.Presentation.UI;
using Isekai.Simulation.Living;
using Isekai.Simulation.Network;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Town;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>
/// Sonde de la partie à deux : deux jeux lancés ensemble, « --host --probe=duo » et « --join=127.0.0.1 --probe=duo ».
/// Ils se rejoignent, descendent dans un donjon, s'y battent, partagent, et remontent ; chacun vérifie son côté.
/// </summary>
public partial class WorldController
{
    private const int DuoHoard = 25;

    /// <summary>Une compagnie inventée, morte seulement dans le monde de l'hôte.</summary>
    private const string DuoMark = "Compagnie de la sonde";

    private async Task ProbeDuo()
    {
        _tutorial.Skip();
        if (IsGuest)
        {
            await ProbeDuoGuest();
        }
        else
        {
            // Comme en vrai : on joue seul, puis on invite un ami en pleine partie.
            NetworkService net = Game.Instance.Net;
            Probe(_role == NetRole.Offline && net.Social is not null, "la partie devait commencer porte fermée");
            Probe(net.Invite("demo1", Game.Instance.Saves.GameName) && _role == NetRole.Host && net.Social?.Door == DoorPolicy.InviteOnly, "inviter un ami n'ouvre pas la porte");
            await ProbeDuoHost();
        }
    }

    /// <summary>Avant qu'on frappe à la porte : de quoi reconnaître ce monde, et ce qui n'est qu'à celui qui l'héberge.</summary>
    private void MarkDuoWorld()
    {
        _deadParties.Add(DuoMark);
        _partyMoods[DuoMark] = 12;
        _playSecondsAtLoad += 5000;
        _blessings.Receive(Boon.Ore, Today, PlaySeconds);
    }

    /// <summary>Personne ne doit attaquer l'ami avant l'heure.</summary>
    private void ClearAround(Simulation.Hex.HexCoord cell)
    {
        foreach (WorldMonster near in _monsters.Where(m => m.Cell.DistanceTo(cell) <= 3 && !m.Busy).ToList())
        {
            _monsters.Remove(near);
            near.View.QueueFree();
        }
    }

    /// <summary>Attend que ce soit vrai, sans bloquer le jeu.</summary>
    private async Task<bool> Until(Func<bool> ready, string what, int seconds = 20)
    {
        ulong limit = Time.GetTicksMsec() + (ulong)(seconds * 1000);
        while (!ready() && Time.GetTicksMsec() < limit)
        {
            await Frames(1);
        }

        bool ok = ready();
        Probe(ok, what);
        return ok;
    }

    private async Task ProbeDuoHost()
    {
        WorldParty? Guest() => _parties.FirstOrDefault(p => p.RemotePeer is not null);
        if (!await Until(() => Guest() is not null, "personne ne rejoint la partie", 40))
        {
            return;
        }

        DungeonSite site = _dungeonSites[0];
        StandOn(site.Cell);
        Refreshed();
        _crewOverride = false;
        WorldParty guest = Guest()!;
        Probe(Game.Instance.Net.Guests.Count == 1, "l'ami n'apparaît pas dans la liste");
        _pauseMenu.OpenFriends();
        await Frames(2);
        Probe(!GetTree().Paused, "le menu pause fige le jeu de l'ami");
        _pauseMenu.Close();
        ClearAround(site.Cell);
        // Chacun ses bénédictions : le vent cache l'ami, pas l'hôte.
        await Until(() => _friendWalk is { Hushed: true }, "les bêtes ignorent la bénédiction de l'ami");
        Probe(_blessings.Active(PlaySeconds).Select(b => b.Boon).SequenceEqual(new[] { Boon.Ore }), "l'hôte a reçu les bénédictions de l'ami, ou perdu la sienne");
        Probe(SurfacePreys().All(p => p.Hushed == (p.Friend is not null)), "le vent ne cache pas le bon héros");
        EnterDungeon(site);
        if (!await Until(() => _delver is not null, "l'ami ne descend pas"))
        {
            return;
        }

        Probe(IsBelow(guest) && guest.Members[0].View.GlobalPosition.Y < -50f && guest.Members[0].View.Visible, "l'ami ne se voit pas sous terre");
        Probe(JoiningParties().Contains(guest), "l'ami ne se battra pas en bas");
        await Until(() => _visitors.Values.Any(v => v.PartyMoods.GetValueOrDefault("Aube d'essai") == 7), "ce monde ne retient rien de l'ami");
        await Until(() => guest.Members[0].Sheet is { Deck.Count: > 0 }, "l'ami n'a pas envoyé ses cartes");
        int before = _guards.Count;
        // Un combat court, que les deux héros gagnent quels que soient leurs tirages : c’est le partage qu’on vérifie, pas la chance.
        _guards.ForEach(g => g.Man.Hp = System.Math.Min(g.Man.MaxHp, 8));
        // C'est l'ami qui frappe ; l'hôte n'a pas bougé de l'entrée.
        if (!await Until(() => _combat is not null, "le coup de l'ami n'ouvre pas de combat"))
        {
            return;
        }

        Probe(_lastAllies == 1, $"{_lastAllies} allié(s) au lieu de l'ami seul");
        Probe(_combat!.Link is { Drives: true, Other.Ai: null }, "le jeu joue le héros de l'ami à sa place");
        await PlayFight(90);
        await Frames(3);
        Probe(InDen && _guards.Count < before, "le combat à deux n'a rien changé");
        Probe(IsBelow(guest) && guest.Busy && guest.Members[0].View.GlobalPosition.Y < -50f, "l'ami a quitté le souterrain après le combat");
        int copper = _purse.Copper;
        _hoard = DuoHoard;
        OpenDungeonChest(site);
        _choiceMenu.Close();
        Probe(_purse.Copper == copper + LootSplit.Coins(DuoHoard, 2)[0], "le coffre n'est pas partagé");
        await ToSignal(GetTree().CreateTimer(1.0), SceneTreeTimer.SignalName.Timeout);
        // L'expédition à deux : l'ami suit d'un étage à l'autre sans rien demander, et remonte avec les mêmes cartes.
        GoDeeper(site, OutingWay.Crowd);
        Probe(OnAFloor && _delver is null, "l'ami est compté à l'étage avant d'y être");
        if (!await Until(() => _delver is not null, "l'ami ne suit pas à l'étage"))
        {
            return;
        }

        _outing!.Find("outing_hook");
        await ToSignal(GetTree().CreateTimer(1.0), SceneTreeTimer.SignalName.Timeout);
        LeaveDen();
        _choiceMenu.Close();
        Probe(_delver is null && !guest.Busy && _descentHere is null, "l'ami est resté sous terre");

        await ProbeLoneFights(guest);
        await Until(() => InHamlet && guest.Members[0].View is { Visible: true } friendView && Flat2(friendView.GlobalPosition - _heroView.GlobalPosition).Length() < 40f, "on ne voit pas l'ami au village");
        await ToSignal(GetTree().CreateTimer(1.5), SceneTreeTimer.SignalName.Timeout);
        StandOn(site.Cell);
        Refreshed();

        // L'ami tombe : il se réveille au village, et l'hôte reste en bas.
        await ToSignal(GetTree().CreateTimer(0.5), SceneTreeTimer.SignalName.Timeout);
        ClearAround(site.Cell);
        EnterDungeon(site);
        if (!await Until(() => _delver is not null, "l'ami ne redescend pas"))
        {
            return;
        }

        await ToSignal(GetTree().CreateTimer(1.5), SceneTreeTimer.SignalName.Timeout);
        guest.Members[0].Hp = 0;
        SendReport(guest, "Chute d'essai.", false, null, new System.Collections.Generic.Dictionary<string, int>());
        WakeGuest(guest);
        Probe(_delver is null && InDen && guest.Cell == VillageCell && guest.Members[0].Hp > 0, "l'ami tombé n'est pas rentré au village");

        // Il revient, et coupe sa partie en plein combat.
        if (!await Until(() => _delver is not null, "l'ami ne revient pas après sa chute"))
        {
            return;
        }

        await ToSignal(GetTree().CreateTimer(1.5), SceneTreeTimer.SignalName.Timeout);
        Refreshed();
        _guards.ForEach(g => g.Man.Hp = 1);
        // Cette fois avec la préparation : chacun choisit sa case, et on commence quand les deux sont prêts.
        _probeByHand = true;
        FightRoom(_guards[0].Man, surprise: true);
        _probeByHand = false;
        if (_combat is not { Link.Other: { } friend } fight)
        {
            Probe(false, "le dernier combat ne se partage pas");
            return;
        }

        fight.Autoplay = true;
        Simulation.Hex.HexCoord stood = friend.Position;
        Probe(fight.Preparing && fight.PickAnotherStart() is not null, "l'hôte ne choisit pas sa case");
        fight.PressReady();
        Probe(fight.Preparing, "l'hôte commence sans attendre l'ami");
        await Until(() => friend.Position != stood, "l'ami ne choisit pas sa case");
        await Until(() => !fight.Preparing, "le combat ne commence pas quand les deux sont prêts");
        // On le raccompagne en plein milieu : le jeu doit finir le combat à sa place.
        await ToSignal(GetTree().CreateTimer(1.5), SceneTreeTimer.SignalName.Timeout);
        Game.Instance.Net.TurnAway(Game.Instance.Net.Guests[0].Peer);
        await PlayFight(90);
        await Until(() => Guest() is null, "l'ami parti est encore là");
        Probe(_delver is null && _goneInFight is null, "la place de l'ami parti reste prise");
        LeaveDen();
        Probe(!InDen, "l'hôte ne remonte plus après le départ de l'ami");
    }

    /// <summary>Suit un combat jusqu'au bout : les deux écrans d'accord, et ce héros joué ici.</summary>
    private async Task FollowFight(string which, int seconds = 100)
    {
        if (!await Until(() => _combat is not null, $"{which} : le combat ne s'ouvre pas chez l'ami", 30))
        {
            return;
        }

        Combat.CombatController fight = _combat!;
        int played = 0, turns = 0;
        bool ended = false;
        fight.Finished += session =>
        {
            Simulation.Combat.Combatant hero = fight.Link is { } link ? session.ById(link.HeroId)! : session.Combatants[0];
            played = session.CardUses.Count(u => u.Source == hero);
            turns = session.Round;
            ended = session.IsOver && !fight.Abandoned;
        };
        await PlayFight(seconds);
        Probe(ended, $"{which} : l'ami n'a pas vu la fin (écrans en désaccord ?)");
        Probe(played > 0 || turns <= 1, $"{which} : l'ami n'a joué aucune carte en {turns} tour(s)");
        GD.Print($"Sonde : {which}, l'ami a joué {played} carte(s) en {turns} tour(s).");
    }

    /// <summary>Hôte : loin de nous, l'ami est attaqué, puis il chasse ; nos monstres disparaissent quand il les tue.</summary>
    private async Task ProbeLoneFights(WorldParty guest)
    {
        StandOn(VillageCell);
        await Until(() => guest.Members[0].Data.Visual!.Parts.Contains("Porte_stalker_hat"), "l'hôte ne voit pas le chapeau que l'ami vient de mettre", 20);
        foreach (bool attacked in new[] { true, false })
        {
            await Until(() => guest.Cell == _dungeonSites[0].Cell && !guest.Busy && _time >= _guestSafeUntil, "l'ami n'est pas à l'entrée du donjon", 30);
            ClearAround(guest.Cell);

            int before = _monsters.Count;
            Simulation.Hex.HexCoord spot = guest.Cell.Neighbors().First(IsLand);
            SpawnMonster(Species.Where(m => m.Visual is not null && (m.Temperament == Isekai.Simulation.World.Temperament.Aggressive) == attacked
                // Un monstre trop faible pour l'ami le fuirait.
                && (!attacked || !Isekai.Simulation.World.ExplorationAi.Avoids(m.Level, guest.Members[0].Data.Level, m.AvoidLevelGap))).MinBy(m => m.Level)!, spot);
            if (_monsters.Count == before)
            {
                Probe(false, $"pas de monstre à placer ({(attacked ? "attaqué" : "en chasse")})");
                return;
            }

            WorldMonster foe = _monsters[^1];
            // À un souffle de la fin, l'agresseur s'enfuirait avant que l'ami ait joué.
            foe.Hp = attacked ? Mathf.CeilToInt(foe.MaxHp * 0.6f) : 1;
            // Un héros immobile ne se remarque que de près et de face, surtout la nuit.
            Vector3 friendAt = guest.Members[0].View.GlobalPosition;
            foe.View.SnapTo(Grid.OnGround(friendAt.Lerp(foe.View.GlobalPosition, attacked ? 0.35f : 1f)));
            foe.View.FaceNow(friendAt);
            if (!await Until(() => _guestFoes is not null, $"l'ami seul ne se bat pas ({(attacked ? "attaqué" : "en chasse")})", 30))
            {
                Log.Info(LogCategory, $"{foe.DisplayName} niv. {foe.Level} contre {guest.Members[0].Data.Level}, {TemperOf(foe, guest.Members[0].Data.Level)}, vigilance {foe.Awareness.Level:0.00}, à {Flat2(foe.View.GlobalPosition - guest.Members[0].View.GlobalPosition).Length():0.0} m, dalles {foe.Cell} et {guest.Cell}, présent {_monsters.Contains(foe)}, occupé {foe.Busy}, chasse {foe.Hunting}, proies {string.Join(" ; ", SurfacePreys())}, marche {_friendWalk}.");
                continue;
            }

            Probe(foe.Busy && guest.Busy && _brawls.Count > 0, "on ne voit pas que l'ami se bat");
            await Until(() => _guestFoes is null && !_monsters.Contains(foe), $"le combat de l'ami seul ne finit pas ({(attacked ? "attaqué" : "en chasse")})", 90);
            Probe(!_monsters.Contains(foe) && !guest.Busy, $"le monstre vaincu par l'ami est encore là ({(attacked ? "attaqué" : "en chasse")})");
        }
    }

    private async Task ProbeDuoGuest()
    {
        Probe(_saves.IsVisiting && _deadParties.Contains(DuoMark) && PlaySeconds >= 4999, $"l'ami n'est pas dans le monde de l'hôte (visite {_saves.IsVisiting}, marque {_deadParties.Contains(DuoMark)}, horloge {PlaySeconds:0})");
        Probe(!_partyMoods.ContainsKey(DuoMark), "l'ami a hérité des relations de l'hôte");
        Probe(_loadout.Owned.Count > 0 && _progress.Deck.Count > 0 && _heroHp == MaxHeroHp, "l'ami est arrivé sans son équipement");
        await Until(() => _guestNetId != 0, "l'hôte ne reconnaît pas l'ami");
        Probe(!_blessings.Active(PlaySeconds).Any() && _blessings.Listens(Boon.Ore, Today), "l'ami a hérité des bénédictions de l'hôte");
        _blessings.Receive(Boon.Fish, Today, PlaySeconds);
        _blessings.Receive(Boon.Wind, Today, PlaySeconds);
        Probe(_blessings.Active(PlaySeconds).Count() == 2, "les bénédictions de l'ami ne se cumulent pas");
        _inventory.Add("stalker_hat", 1);
        Probe(_outfit.Equip("stalker_hat", _inventory), "l'ami ne peut pas mettre son chapeau");
        _partyMoods["Aube d'essai"] = 7;
        SaveNow();
        if (!await FollowInDuo())
        {
            return;
        }

        _blessings.Restore(System.Array.Empty<Blessing>()); // la suite se joue sans aide
        DenPlan plan = _den!.Plan;
        // Les gardiens d'un recoin ne comptent pas pour le contrat : on prend le premier d'une vraie salle.
        bool Inside(Shade s, IEnumerable<DenRoom> rooms) => rooms.Any(r => System.Numerics.Vector2.Distance(r.Center, new(s.Figure.X, s.Figure.Y)) <= r.Radius);
        Shade guard = _shades.Values.Where(s => s.Guard is not null && Inside(s, plan.Rooms)).OrderBy(s => Flat2(s.View.GlobalPosition - _heroView.GlobalPosition).Length()).First();
        Probe(_shades.Values.Where(s => s.Guard is not null).All(s => Inside(s, plan.Rooms.Concat(plan.Nooks.Select(n => n.Room)))), "un garde est hors des salles : les deux plans diffèrent");
        // Derrière lui, accroupi.
        Crouch(true);
        _heroView.SnapTo(_den.At(_den.Plan.Step(new(guard.Figure.X, guard.Figure.Y), new(-1.3f * Mathf.Sin(guard.Figure.Yaw), -1.3f * Mathf.Cos(guard.Figure.Yaw)))));
        await ToSignal(GetTree().CreateTimer(0.35), SceneTreeTimer.SignalName.Timeout);
        // Un contrat d'essai sur ce donjon ; les vrais naissent du monde, quand il déborde.
        _guild.ActiveQuests.ToList().ForEach(q => _guild.Abandon(q.Id));
        var contract = new QuestDefinition("probe_delve", "Contrat d'essai", string.Empty, QuestKind.Delve, _dungeonSites[0].Data.Id, 1, AdventurerRank.F, 10, 10, 1, 0);
        Probe(_guild.Post(contract) && _guild.Accept(contract.Id, _inventory, PlaySeconds), "l'ami ne peut pas prendre le contrat du donjon");
        int xp = _progress.Xp, level = _progress.Level, copper = _purse.Copper;
        Offer? strike = DenOffer(_heroView.GlobalPosition);
        Probe(_fightBelow || strike?.Kind == ContourKind.Attack, "on ne propose pas à l'ami de frapper");
        strike?.Open();
        await FollowFight("à deux");
        await Until(() => !_fightBelow, "le combat ne finit jamais chez l'ami", 120);
        Probe(_progress.Level > level || _progress.Xp > xp, "l'ami n'a pas eu sa part d'expérience");
        await Until(() => _guild.Progress(contract, _inventory) > 0, "la salle vidée ne compte pas pour le contrat de l'ami");
        _guild.Abandon(contract.Id);
        _guild.Withdraw(contract.Id);
        await Until(() => _purse.Copper == copper + LootSplit.Coins(DuoHoard, 2)[1], "l'ami n'a pas eu sa part du coffre");
        await Until(() => InDen && !_changingRoom && _followed?.Dungeon?.Contains('#') == true, "l'ami ne suit pas l'hôte à l'étage");
        await Until(() => !InDen && !_changingRoom, "l'ami ne remonte pas avec l'hôte");
        Probe(_progress.Collection.Contains("outing_hook"), "l'ami n'a pas la carte trouvée à deux");
        Probe(_shades.Count == 0 && _heroView.GlobalPosition.Y > -50f && Grid.Visible, "l'ami est mal revenu en surface");
        StandOn(_dungeonSites[0].Cell);
        await Until(() => _puppets.Values.Any(p => p.View.Visible), "l'ami ne revoit personne en surface", 20);
        _heroHp = MaxHeroHp;
        await FollowFight("seul, attaqué");
        await Until(() => _combat is null && _puppets.Values.Any(p => p.Entity is { Kind: NetEntityKind.Monster, Busy: false } && p.Cell.DistanceTo(_heroCell) <= 1), "l'ami ne voit pas de gibier", 30);
        Puppet game = _puppets.Values.Where(p => p.Entity is { Kind: NetEntityKind.Monster, Busy: false }).OrderBy(p => p.Cell.DistanceTo(_heroCell)).First();
        _heroView.SnapTo(game.View.GlobalPosition + new Vector3(1f, 0f, 0f));
        Offer? hunt = GuestStrikeOffer(_heroView.GlobalPosition);
        Probe(hunt is not null, "on ne propose pas à l'ami de chasser");
        // On contrôle la partie à deux, pas sa survie : il repart en pleine forme.
        _heroHp = MaxHeroHp;
        hunt?.Open();
        await FollowFight("seul, en chasse");
        StandOn(VillageCell);
        await Until(() => InHamlet && _puppets.TryGetValue(HostHeroNetId, out Puppet? host) && host.View.Visible && Flat2(host.View.GlobalPosition - _heroView.GlobalPosition).Length() < 40f, "l'ami ne voit pas l'hôte au village");
        await ToSignal(GetTree().CreateTimer(1.5), SceneTreeTimer.SignalName.Timeout);
        if (!await FollowInDuo())
        {
            return;
        }

        await Until(() => !InDen, "l'ami tombé reste sous terre");
        Probe(_heroCell == VillageCell && _heroHp > 0, "l'ami tombé ne se réveille pas au village");
        if (await FollowInDuo())
        {
            await Until(() => _combat is not null, "l'ami ne voit pas le dernier combat");
            if (_combat is not { Link: not null } fight)
            {
                return;
            }

            Simulation.Combat.Combatant hero = fight.Session.ById(fight.Link.HeroId)!;
            // L'hôte choisit la sienne d'abord : la même case, au même instant, ne va qu'à un seul.
            await ToSignal(GetTree().CreateTimer(0.6), SceneTreeTimer.SignalName.Timeout);
            Simulation.Hex.HexCoord? wanted = fight.PickAnotherStart();
            Probe(wanted is not null, "l'ami n'a pas le choix de sa case");
            await Until(() => hero.Position == wanted, "l'ami ne se place pas où il veut");
            fight.PressReady();
            await Until(() => !fight.Preparing, "le combat ne commence pas chez l'ami");
            await Until(() => Game.Instance.Net.Farewell?.Contains("raccompagné") == true, "l'ami raccompagné ne rentre pas chez lui");
        }
    }

    /// <summary>« --show=duo » : les deux héros au bord de la première salle (captures ; un jeu avec --host, l'autre avec --join).</summary>
    private async Task ShowDuo()
    {
        if (IsGuest)
        {
            if (await FollowInDuo())
            {
                Crouch(true);
                _heroView.SnapTo(_den!.At(_den.Plan.Step(_den.Plan.Rooms[0].Center, new(1.2f, 3.6f))));
            }

            return;
        }

        if (await Until(() => _parties.Any(p => p.RemotePeer is not null), "personne ne rejoint la partie", 40))
        {
            StandOn(_dungeonSites[0].Cell);
            EnterDungeon(_dungeonSites[0]);
            Crouch(true);
            _heroView.SnapTo(_den!.At(_den.Plan.Step(_den.Plan.Rooms[0].Center, new(-1.2f, 4f))));
            if (OS.GetCmdlineUserArgs().Contains("--show=duofight") && await Until(() => _delver is not null, "l'ami ne descend pas"))
            {
                // Le combat s'ouvre dès que les deux sont là, joué à la main (« --demo-plan » compose les tours).
                await ToSignal(GetTree().CreateTimer(1.5), SceneTreeTimer.SignalName.Timeout);
                FightRoom(_guards[0].Man, surprise: true);
            }
        }
    }

    /// <summary>L'invité va à l'entrée et rejoint l'hôte (sondes, captures).</summary>
    private async Task<bool> FollowInDuo()
    {
        if (!await Until(() => _guestNetId != 0, "l'hôte n'accueille pas l'ami", 40))
        {
            return false;
        }

        StandOn(_dungeonSites[0].Cell);
        if (!await Until(() => !InHamlet && FindOffer()?.Text.StartsWith("rejoindre", StringComparison.Ordinal) == true, "on ne propose pas à l'ami de descendre"))
        {
            return false;
        }

        FindOffer()!.Open();
        return await Until(() => InDen && !_changingRoom && _shades.Values.Any(s => s.Guard is not null), "l'ami ne voit personne sous terre")
            && await Until(() => _shades.ContainsKey(HostHeroNetId), "l'ami ne voit pas l'hôte");
    }
}
